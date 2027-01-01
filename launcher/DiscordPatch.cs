using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

internal sealed partial class Launcher
{
    private enum ArchiveKind { Unknown, Missing, Archive, Shim }

    private static void InspectResources(Edition edition)
    {
        string resources = edition.Resources;
        try
        {
            foreach (string dir in new[] { edition.Folder, Path.GetDirectoryName(resources), resources })
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return;
            string ignored;
            edition.Backup = InspectArchive(Path.Combine(resources, "_app.asar"), out ignored);
            edition.Active = InspectArchive(Path.Combine(resources, "app.asar"), out edition.Patcher);
            edition.PatcherExists = edition.Patcher != null && File.Exists(edition.Patcher);
            var temp = InspectArchive(Path.Combine(resources, "app.asar.tmp"), out ignored);
            edition.SafeTemporary = temp == ArchiveKind.Missing || temp == ArchiveKind.Shim;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Le CLI v1.5.2 écrit exactement deux entrées ASAR. Un simple require trouvé dans un autre fichier ne suffit pas.
    private static ArchiveKind InspectArchive(string path, out string patcher)
    {
        patcher = null;
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return ArchiveKind.Unknown;
            using (var reader = new BinaryReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
            {
                long length = reader.BaseStream.Length;
                if (length < 26 || reader.ReadUInt32() != 4) return ArchiveKind.Unknown;
                long header = reader.ReadUInt32(), payload = reader.ReadUInt32(), jsonLength = reader.ReadUInt32();
                if (header != payload + 4 || payload != ((jsonLength + 3) / 4) * 4 + 4 || jsonLength < 10 ||
                    header + 8 >= length || Encoding.ASCII.GetString(reader.ReadBytes(10)) != "{\"files\":{") return ArchiveKind.Unknown;
                // L’index du chargeur épinglé ne contient que deux entrées, quelle que soit la longueur du chemin.
                if (jsonLength > 512) return ArchiveKind.Archive;
                reader.BaseStream.Position = 16;
                string index = Encoding.UTF8.GetString(reader.ReadBytes((int)jsonLength));
                bool loaderIndex = index.StartsWith("{\"files\":{\"index.js\":{\"size\":", StringComparison.Ordinal) &&
                    index.Contains("\"offset\":\"0\"},\"package.json\":{\"size\":");
                if (length > 65536) return loaderIndex ? ArchiveKind.Unknown : ArchiveKind.Archive;
                reader.BaseStream.Position = 8 + header;
                byte[] bytes = reader.ReadBytes((int)(length - reader.BaseStream.Position));
                const string manifest = "{\n\t\"name\": \"discord\",\n\t\"main\": \"index.js\"\n}";
                string body = Encoding.UTF8.GetString(bytes);
                if (!loaderIndex && body.IndexOf("patcher.js", StringComparison.OrdinalIgnoreCase) < 0 && !body.EndsWith(manifest, StringComparison.Ordinal))
                    return ArchiveKind.Archive;
                if (!body.EndsWith(manifest, StringComparison.Ordinal)) return ArchiveKind.Unknown;
                int size = bytes.Length - manifest.Length;
                string expected = "{\"files\":{\"index.js\":{\"size\":" + size + ",\"offset\":\"0\"},\"package.json\":{\"size\":" +
                    manifest.Length + ",\"offset\":\"" + size + "\"}}}";
                if (index != expected) return ArchiveKind.Unknown;
                var match = Regex.Match(body.Substring(0, body.Length - manifest.Length), @"\Arequire\((""(?:(?:\\.)|[^""\\])*"")\)\z");
                if (!match.Success) return ArchiveKind.Unknown;
                string target = FullLocalPath(new JavaScriptSerializer().Deserialize<string>(match.Groups[1].Value));
                if (!String.Equals(Path.GetFileName(target), "patcher.js", StringComparison.OrdinalIgnoreCase)) return ArchiveKind.Unknown;
                patcher = target;
                return ArchiveKind.Shim;
            }
        }
        catch (FileNotFoundException) { return ArchiveKind.Missing; }
        catch (DirectoryNotFoundException) { return ArchiveKind.Missing; }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        return ArchiveKind.Unknown;
    }

    private sealed class PatchIssue : InvalidOperationException
    {
        internal readonly string HelpKey, ActionKey;
        internal readonly Func<Task> Recover;
        internal PatchIssue(string message, string help, string action, Func<Task> recover, Exception cause)
            : base(message, cause) { HelpKey = help; ActionKey = action; Recover = recover; }
    }

    private PatchIssue PatchProblem(Edition target, bool remove, bool reopen, string originalDigest, Exception cause)
    {
        string expected = Path.Combine(repo, "dist", "patcher.js");
        string state = target.StateKey(expected);
        string meaning = target.Name + " · " + T(state == "Detected" ? "DiscordIntact" : state);
        if (target.Intact && remove)
            return new PatchIssue(meaning, "PatchAlreadyRestored", null, null, cause);
        if (target.Intact && target.SafeTemporary)
            return new PatchIssue(meaning, "PatchApplyHelp", "PatchApplyAgain",
                () => ChangePatch(target, false, reopen, true, originalDigest), cause);
        if (target.CanUnpatch)
            return new PatchIssue(meaning, "PatchRemoveHelp", "PatchRestore",
                () => ChangePatch(target, true, reopen, true, originalDigest), cause);
        if (target.Backup == ArchiveKind.Archive && target.Active == ArchiveKind.Missing && originalDigest != null)
            return new PatchIssue(meaning, "PatchMoveHelp", "PatchRestore",
                () => RestoreOriginal(target, originalDigest, reopen), cause);
        return RepairDiscord(target, cause);
    }

    private PatchIssue RepairDiscord(Edition target, Exception cause)
    {
        return new PatchIssue(target.Name + " · " + T("PatchIncomplete"), "PatchRepairHelp", "PatchDownloadDiscord", () =>
        {
            using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://discord.com/download")
                { UseShellExecute = true })) { }
            return Task.FromResult(0);
        }, cause);
    }

    private async Task RestoreOriginal(Edition selected, string digest, bool reopen)
    {
        var target = ValidateEdition(selected);
        try
        {
            if (ProbeDiscord(target)) throw new InvalidOperationException(T("CloseDiscordManually"));
            await Task.Run(() =>
            {
                if (target.Active != ArchiveKind.Missing || target.Backup != ArchiveKind.Archive)
                    throw RepairDiscord(target, null);
                string backup = Path.Combine(target.Resources, "_app.asar");
                using (var file = File.Open(backup, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    if (HashStream(file) != digest) throw RepairDiscord(target, null);
                    operation.Token.ThrowIfCancellationRequested();
                    File.Move(backup, Path.Combine(target.Resources, "app.asar"));
                }
            });
            target = ValidateEdition(target);
            if (!target.Intact) throw PatchProblem(target, true, false, null, null);
            ReportNotice("UninstallVerified", target.Name);
            if (reopen) await OpenDiscord(target);
        }
        finally { RefreshEdition(selected); }
    }

    private void RefreshEdition(Edition selected)
    {
        var current = FindEdition(selected.Name, selected.Folder, Path.GetFileNameWithoutExtension(selected.Executable));
        if (current == null) editions.Remove(selected.Name);
        else editions[selected.Name] = current;
        RenderTargets();
    }
}
