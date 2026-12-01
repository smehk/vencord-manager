using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

// Works out which plugins are inside whatever the user picked or dropped, before anything is copied.
internal sealed partial class Launcher
{
    private const long ArchiveLimit = 200L * 1024 * 1024;
    private const int ArchiveEntryLimit = 5000;
    private static readonly string[] PluginIndexNames = { "index.ts", "index.tsx", "index.js", "index.jsx" };
    private static readonly string[] ImportExtensions = { ".ts", ".tsx", ".js", ".jsx", ".mjs", ".json", ".css" };
    // Static imports and re-exports of a relative file. Type-only ones disappear when Vencord is built.
    private static readonly Regex RelativeImport = new Regex(
        @"^[ \t]*(?:import\s*|(?:import|export)\b(?!\s+type\b)[^;""'`()=]*?\bfrom\s*)[""'](\.{1,2}/[^""'\r\n]*)[""']",
        RegexOptions.Multiline);

    private sealed class PluginCandidate { public string Source, Name; }
    private sealed class PluginIssue { public string Item, Reason, Detail; }

    private sealed class PluginSelection
    {
        public readonly List<PluginCandidate> Plugins = new List<PluginCandidate>();
        public readonly List<PluginIssue> Issues = new List<PluginIssue>();
        public readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Root;
        public int Budget;

        public void Reject(string item, string reason, string detail = null)
        {
            Issues.Add(new PluginIssue { Item = item, Reason = reason, Detail = detail });
        }
    }

    private static bool IsFileError(Exception error)
    {
        return error is IOException || error is UnauthorizedAccessException || error is ArgumentException ||
            error is NotSupportedException || error is InvalidDataException || error is System.Security.SecurityException ||
            error is System.ComponentModel.Win32Exception;
    }

    private static PluginSelection InspectPlugins(string[] paths, string root, string workspace)
    {
        var selection = new PluginSelection { Root = Path.GetFullPath(root) };
        foreach (var installed in ScanPlugins(root).Entries) selection.Names.Add(installed.Name);
        for (int i = 0; i < paths.Length; i++)
        {
            string item = paths[i];
            int before = selection.Plugins.Count + selection.Issues.Count;
            try
            {
                string full = Path.GetFullPath(paths[i]);
                string source = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Path.GetFileName(source).Length != 0) item = Path.GetFileName(source);
                selection.Budget = 2000;
                // A whole drive is never a plugin.
                if (!String.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase))
                    InspectItem(source, item, Path.Combine(workspace, i.ToString()), selection);
            }
            catch (Exception error)
            {
                if (!IsFileError(error)) throw;
                selection.Reject(item, "PluginIssueUnreadable");
            }
            if (selection.Plugins.Count + selection.Issues.Count == before) selection.Reject(item, "PluginIssueNone");
        }
        return selection;
    }

    private static void InspectItem(string source, string item, string workspace, PluginSelection selection)
    {
        if (Directory.Exists(source))
        {
            if (IsInside(selection.Root, source)) selection.Reject(item, "PluginIssueVencord");
            else CollectPlugins(source, item, 3, selection);
            return;
        }

        string extension = Path.GetExtension(source).ToLowerInvariant();
        if (extension == ".zip" || extension == ".rar" || extension == ".7z")
        {
            string content = Path.Combine(workspace, "content");
            Directory.CreateDirectory(content);
            string problem = ExtractArchive(source, extension, workspace, content);
            if (problem != null) selection.Reject(item, problem);
            else CollectPlugins(content, Path.GetFileNameWithoutExtension(source), 3, selection);
            return;
        }
        if (PluginIndexNames.Contains(item, StringComparer.OrdinalIgnoreCase) && DefinedPluginName(source) != null)
            selection.Reject(item, "PluginIssueLoose");
        else CollectPluginFile(source, selection);
    }

    private static void CollectPlugins(string folder, string name, int depth, PluginSelection selection)
    {
        string index = PluginIndexNames.Select(entry => Path.Combine(folder, entry)).FirstOrDefault(File.Exists);
        string defined = index == null ? null : DefinedPluginName(index);
        if (defined != null)
        {
            AddCandidate(folder, CleanPluginName(name), defined, index, selection);
            return;
        }
        // A copy of Vencord contains hundreds of official plugins: adding them again would break the build.
        if (Directory.Exists(Path.Combine(folder, "src", "plugins")))
        {
            selection.Reject(name, "PluginIssueVencord");
            return;
        }
        foreach (string file in Directory.GetFiles(folder))
        {
            if (--selection.Budget < 0) return;
            if (!PluginIndexNames.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)) CollectPluginFile(file, selection);
        }
        if (depth == 0) return;
        foreach (string child in Directory.GetDirectories(folder))
        {
            if (--selection.Budget < 0) return;
            string childName = Path.GetFileName(child);
            if (SkippedFolder(child, childName)) continue;
            bool generic = new[] { "src", "plugin", "dist" }.Contains(childName, StringComparer.OrdinalIgnoreCase);
            CollectPlugins(child, generic ? name : childName, depth - 1, selection);
        }
    }

    private static bool SkippedFolder(string path, string name)
    {
        return name.StartsWith(".") || name.StartsWith("_") || name == "node_modules" ||
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }

    private static void CollectPluginFile(string file, PluginSelection selection)
    {
        string name = Path.GetFileName(file);
        if (name.EndsWith(".plugin.js", StringComparison.OrdinalIgnoreCase))
        {
            selection.Reject(name, "PluginIssueBetterDiscord");
            return;
        }
        if (name.StartsWith(".") || name.StartsWith("_") ||
            !Regex.IsMatch(name, @"(?<!\.d)\.(?:tsx?|jsx?)$", RegexOptions.IgnoreCase)) return;
        string defined = DefinedPluginName(file);
        if (defined == null) return;
        AddCandidate(file, CleanPluginName(Path.GetFileNameWithoutExtension(file)) + Path.GetExtension(file), defined, file, selection);
    }

    private static void AddCandidate(string source, string name, string defined, string entry, PluginSelection selection)
    {
        string destination = Path.Combine(selection.Root, name);
        string title = defined.Length == 0 ? name : defined;
        if (PluginExists(selection.Root, name) || selection.Names.Contains(title) ||
            selection.Plugins.Any(plugin => plugin.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            selection.Reject(name, "PluginIssueExists");
            return;
        }
        string missing = MissingImport(source, destination, entry);
        if (missing != null)
        {
            selection.Reject(name, "PluginIssueMissing", missing);
            return;
        }
        selection.Names.Add(title);
        selection.Plugins.Add(new PluginCandidate { Source = source, Name = name });
    }

    private static bool PluginExists(string root, string name)
    {
        string destination = Path.Combine(root, name), archived = Path.Combine(root, DisabledPrefix + name);
        return File.Exists(destination) || Directory.Exists(destination) || File.Exists(archived) || Directory.Exists(archived);
    }

    // "AutoWatch (1)" and "AutoWatch-main" are downloads of AutoWatch.
    private static string CleanPluginName(string name)
    {
        string clean = Regex.Replace(name, @"(?:\s*\(\d+\)|\s+-\s+(?:Copie|Copy)|-(?:main|master))+$", "", RegexOptions.IgnoreCase)
            .TrimStart('.', '_').Trim();
        return clean.Length == 0 || clean.Equals("index", StringComparison.OrdinalIgnoreCase) ? "Plugin" : clean;
    }

    // Null when the file does not define a Vencord plugin, empty when the plugin has no readable name.
    private static string DefinedPluginName(string file)
    {
        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return null;
        using (var reader = new StreamReader(file, true))
        {
            var buffer = new char[128 * 1024];
            string content = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
            var definition = Regex.Match(content, @"\bdefinePlugin\s*\(\s*\{");
            return definition.Success ? PluginField(content.Substring(definition.Index), "name") ?? "" : null;
        }
    }

    // One missing file stops the build of Vencord and every other plugin, so it is found before the copy.
    private static string MissingImport(string source, string destination, string entry)
    {
        bool folder = Directory.Exists(source);
        var queue = new Queue<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        queue.Enqueue(entry);
        if (folder)
        {
            string native = ResolveImport(Path.Combine(source, "native"));
            if (native != null) queue.Enqueue(native);
        }
        while (queue.Count != 0 && seen.Count < 500)
        {
            string file = queue.Dequeue();
            if (!seen.Add(file) || !Regex.IsMatch(file, @"\.(?:tsx?|jsx?|mjs)$", RegexOptions.IgnoreCase) ||
                new FileInfo(file).Length > 4 * 1024 * 1024) continue;
            string installed = folder ? destination + file.Substring(source.Length) : destination;
            foreach (Match match in RelativeImport.Matches(File.ReadAllText(file)))
            {
                string reference = match.Groups[1].Value;
                string relative = reference.Split('?')[0].Replace('/', Path.DirectorySeparatorChar);
                string target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(installed), relative))
                    .TrimEnd(Path.DirectorySeparatorChar);
                bool own = folder && IsInside(target, destination);
                string found = ResolveImport(own ? source + target.Substring(destination.Length) : target);
                if (found == null) return reference;
                if (own) queue.Enqueue(found);
            }
        }
        return null;
    }

    private static string ResolveImport(string path)
    {
        if (File.Exists(path)) return path;
        var options = ImportExtensions.Select(extension => path + extension).ToList();
        // TypeScript sources may name the compiled file.
        if (path.EndsWith(".js", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jsx", StringComparison.OrdinalIgnoreCase))
            options.AddRange(new[] { Path.ChangeExtension(path, ".ts"), Path.ChangeExtension(path, ".tsx") });
        options.AddRange(PluginIndexNames.Select(name => Path.Combine(path, name)));
        return options.FirstOrDefault(File.Exists);
    }

    private static bool IsInside(string path, string folder)
    {
        return path.Equals(folder, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    // Returns the reason when the archive cannot be used, null when it has been extracted into content.
    private static string ExtractArchive(string archive, string extension, string workspace, string content)
    {
        if (new FileInfo(archive).Length > ArchiveLimit) return "PluginIssueTooBig";
        try
        {
            return extension == ".zip" ? ExtractZip(archive, content) : ExtractWithWindows(archive, extension, workspace, content);
        }
        catch (Exception error)
        {
            if (!IsFileError(error)) throw;
            return "PluginIssueArchive";
        }
    }

    private static string ExtractZip(string archive, string content)
    {
        // The real long path: %TEMP% may be a short one, which GetFullPath expands below.
        content = Path.GetFullPath(content);
        long total = 0;
        using (var zip = ZipFile.OpenRead(archive))
        {
            if (zip.Entries.Count > ArchiveEntryLimit) return "PluginIssueTooBig";
            var buffer = new byte[65536];
            foreach (var entry in zip.Entries)
            {
                string relative = entry.FullName.Replace('\\', '/');
                if (relative.EndsWith("/") || relative.Split('/').Any(part => part == "node_modules" || part == ".git" || part == "__MACOSX")) continue;
                string target = Path.GetFullPath(Path.Combine(content, relative));
                // An entry must never be written outside the temporary folder.
                if (target.Length <= content.Length || !IsInside(target, content)) return "PluginIssueArchive";
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var input = entry.Open())
                using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                {
                    int count;
                    // Counts the real bytes: the size written in the archive can lie.
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        if ((total += count) > ArchiveLimit) return "PluginIssueTooBig";
                        output.Write(buffer, 0, count);
                    }
                }
            }
        }
        return null;
    }

    // Windows ships bsdtar, which reads RAR and 7z and refuses paths that leave the target folder.
    private static string ExtractWithWindows(string archive, string extension, string workspace, string content)
    {
        string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        if (!File.Exists(tar)) return "PluginIssueArchive";
        // A plain local name avoids any trouble with accents or options in the original one.
        string copy = "archive" + extension;
        File.Copy(archive, Path.Combine(workspace, copy));
        var info = new ProcessStartInfo(tar, "-xf " + copy + " -C content")
        {
            WorkingDirectory = workspace, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
        };
        using (var process = Process.Start(info))
        {
            // A password prompt reads the end of the input and fails instead of waiting.
            process.StandardInput.Close();
            var elapsed = Stopwatch.StartNew();
            bool tooBig = false;
            while (!process.WaitForExit(150))
            {
                tooBig = ExtractedTooMuch(content);
                if (!tooBig && elapsed.Elapsed < TimeSpan.FromMinutes(1)) continue;
                try { process.Kill(); } catch (InvalidOperationException) { }
                process.WaitForExit(5000);
                return tooBig ? "PluginIssueTooBig" : "PluginIssueArchive";
            }
            return process.ExitCode != 0 ? "PluginIssueArchive" : ExtractedTooMuch(content) ? "PluginIssueTooBig" : null;
        }
    }

    private static bool ExtractedTooMuch(string folder)
    {
        long total = 0;
        int entries = 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(folder));
        while (pending.Count != 0)
            foreach (var entry in pending.Pop().EnumerateFileSystemInfos())
            {
                if (++entries > ArchiveEntryLimit) return true;
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                var file = entry as FileInfo;
                if (file == null) pending.Push((DirectoryInfo)entry);
                else if ((total += file.Length) > ArchiveLimit) return true;
            }
        return false;
    }
}
