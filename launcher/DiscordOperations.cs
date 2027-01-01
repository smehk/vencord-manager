using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class Launcher
{
    // Empreinte de l’asset Windows de la release immuable Vencord/Installer v1.5.2.
    private const string InstallerUrl = "https://github.com/Vencord/Installer/releases/download/v1.5.2/VencordInstallerCli.exe";
    private readonly string installerDigest = "sha256:cec1ec06df7a90604c8d89fc32cdd6b4aa5fc9e81890bfea14fbc2d03e071556";
    private Func<HttpClient> installerClient = ReleaseClient;
    private const int InstallerSizeLimit = 64 * 1024 * 1024;

    private Edition ValidateEdition(Edition selected)
    {
        var current = FindEdition(selected.Name, selected.Folder, Path.GetFileNameWithoutExtension(selected.Executable));
        if (current == null) throw new InvalidOperationException(T("MissingDiscord"));
        if (current.AccessDenied) throw new InvalidOperationException(T("DiscordFolderDenied"));
        if (!String.Equals(current.Resources, selected.Resources, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(T("PatchVersionChanged"));
        return current;
    }

    private Task ApplyPlugins() { return ApplyEdition(true); }

    private Task ApplyEdition(bool build)
    {
        var target = SelectedTarget();
        if (target == null) { ReportNotice("ChooseEdition"); return Task.FromResult(0); }
        return InApplyWorkflow(async () =>
        {
            NeedRepo();
            bool wasRunning = ProbeDiscord(ValidateEdition(target));
            if (build) await BuildVencord();
            await ChangeInstallation(target, false, wasRunning, build);
        });
    }

    private Task Uninject()
    {
        var target = SelectedTarget();
        if (target == null) { ReportNotice("ChooseEdition"); return Task.FromResult(0); }
        if (!Confirm(String.Format(T("UninjectQuestion"), target.Name))) return Task.FromResult(0);
        return InWorkflow(() => ChangeInstallation(target, true));
    }

    private Task ChangeInstallation(Edition selected, bool remove, bool wasRunning = false, bool closeAndReopen = true)
    {
        return ChangePatch(selected, remove, wasRunning, closeAndReopen, null);
    }

    private async Task ChangePatch(Edition selected, bool remove, bool wasRunning, bool closeAndReopen, string recoveryDigest)
    {
        NeedRepo();
        var target = ValidateEdition(selected);
        if (target.OfficialPhoenix || target.Name == "Phoenix") throw new InvalidOperationException(T("PhoenixLaunchOnly"));
        string expected = Path.Combine(repo, "dist", "patcher.js");
        if (!remove && !File.Exists(expected)) throw new InvalidOperationException(T("BuildFirst"));
        bool restart = false;
        ExceptionDispatchInfo failure = null;
        try
        {
            if (remove && target.Intact) { ReportNotice("AlreadyUninstalled"); RefreshEdition(target); return; }
            CheckPatchTarget(target, remove, expected, wasRunning);
            SetStatus(remove ? "Uninjecting" : "InstallingEdition", remove ? null : target.Name);
            AddLine(T("InstallerCheck"));
            await WithVerifiedInstaller(async installer =>
            {
                bool running = ProbeDiscord(target);
                if (running && !closeAndReopen) throw new InvalidOperationException(T("CloseDiscordManually"));
                if (running && (remove || warnBeforeClosingDiscord) && !Confirm(String.Format(T("DiscordQuestion"), target.Name)))
                {
                    SetStatus("Canceled");
                    return;
                }
                if (running)
                {
                    restart = true;
                    await CloseDiscord(target, !remove);
                }
                target = ValidateEdition(target);
                CheckPatchTarget(target, remove, expected, wasRunning || restart);
                if (remove && target.Intact) { ReportNotice("AlreadyUninstalled"); return; }
                string original = Path.Combine(target.Resources, target.Intact ? "app.asar" : "_app.asar");
                string originalDigest = await Task.Run(() => HashFile(original));
                target = ValidateEdition(target);
                CheckPatchTarget(target, remove, expected, wasRunning || restart);
                if (recoveryDigest != null && recoveryDigest != originalDigest)
                    throw RepairDiscord(target, null);
                AddLine(target.Name + " · " + T(target.Intact ? "DiscordIntact" : target.StateKey(expected)));
                var info = CommandInfo(installer, (remove ? "--uninstall" : "--install") + " --location " + QuoteArgument(target.Folder), profile);
                info.EnvironmentVariables["VENCORD_USER_DATA_DIR"] = repo;
                info.EnvironmentVariables["VENCORD_DEV_INSTALL"] = "1";
                operation.Token.ThrowIfCancellationRequested();
                if (ProbeDiscord(target)) throw new InvalidOperationException(T("CloseDiscordManually"));
                AddLine(T(remove ? "Uninjecting" : "Injecting") + " · " + target.Name);
                CommandResult result = null;
                Exception commandError = null;
                try { result = await RunProcess(info, true, false); }
                catch (Exception error) { commandError = error; }
                var actual = ValidateEdition(target);
                if (remove && actual.Intact && await Task.Run(() => HashFile(Path.Combine(actual.Resources, "app.asar"))) != originalDigest)
                    throw RepairDiscord(actual, commandError);
                bool matches = remove ? actual.Intact : actual.StateKey(expected) == "Installed";
                if (commandError != null || result.Code != 0 || !matches)
                    throw PatchProblem(actual, remove, restart || wasRunning, originalDigest,
                        commandError ?? new CommandException(T("InstallerFailed"), result, "VencordInstallerCli"));
                ReportNotice(remove ? "UninstallVerified" : "InstallVerified", target.Name);
                restart |= wasRunning;
            });
        }
        catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }

        try
        {
            if (restart)
            {
                try
                {
                    var current = ValidateEdition(target);
                    var issue = failure == null ? null : failure.SourceException as PatchIssue;
                    if (current.StateKey(expected) != "PatchIncomplete" && (issue == null || issue.ActionKey == null))
                        await OpenDiscord(current);
                }
                catch (IOException) { if (failure == null) throw; ReportNotice("RestartFailed"); }
                catch (Win32Exception) { if (failure == null) throw; ReportNotice("RestartFailed"); }
                catch (InvalidOperationException) { if (failure == null) throw; ReportNotice("RestartFailed"); }
            }
            if (failure != null) failure.Throw();
            if (!remove && statusKey != "Canceled") SetStatus("Applied", target.Name);
        }
        finally
        {
            RefreshEdition(target);
        }
    }

    private void CheckPatchTarget(Edition target, bool remove, string expected, bool reopen)
    {
        if (!target.SafeTemporary || (remove ? !target.Intact && !target.CanUnpatch : target.StateKey(expected) == "PatchIncomplete"))
            throw PatchProblem(target, remove, reopen, null, null);
    }

    private bool ProbeDiscord(Edition target, Action<Process> action = null, bool starting = false)
    {
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        string root = target.Folder.TrimEnd(Path.DirectorySeparatorChar);
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(target.Executable));
        var matches = new System.Collections.Generic.List<Process>();
        try
        {
            foreach (var process in processes)
            {
                string path;
                try
                {
                    if (process.SessionId != session) continue;
                    path = DiscordProcessPath(process);
                }
                catch (Win32Exception)
                {
                    if (starting || process.HasExited) continue;
                    throw new InvalidOperationException(T("DiscordProcessDenied"));
                }
                catch (InvalidOperationException)
                {
                    if (starting || process.HasExited) continue;
                    throw new InvalidOperationException(T("DiscordProcessDenied"));
                }
                if (!String.Equals(path, target.Executable, StringComparison.OrdinalIgnoreCase) &&
                    !IsVersionExecutable(path, root))
                {
                    Edition other;
                    if ((target.Name == "Dev" || target.Name == "Phoenix") &&
                        editions.TryGetValue(target.Name == "Dev" ? "Phoenix" : "Dev", out other) &&
                        String.Equals(path, other.Executable, StringComparison.OrdinalIgnoreCase)) continue;
                    throw new InvalidOperationException(T("OtherDiscordProcess"));
                }
                matches.Add(process);
            }
            if (action != null)
                foreach (var process in matches)
                {
                    try { if (!process.HasExited) action(process); }
                    catch (InvalidOperationException) { if (!process.HasExited) throw; }
                    catch (Win32Exception) { if (!process.HasExited) throw; }
                }
            return matches.Count != 0;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    private static bool IsVersionExecutable(string path, string root)
    {
        string version = Path.GetDirectoryName(path);
        return version != null && Path.GetFileName(version).StartsWith("app-", StringComparison.OrdinalIgnoreCase) &&
            String.Equals(Path.GetDirectoryName(version), root, StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);

    private static string DiscordProcessPath(Process process)
    {
        var path = new StringBuilder(1024);
        int length = path.Capacity;
        // The process image is available without enumerating modules while Windows starts the client.
        if (!QueryFullProcessImageName(process.Handle, 0, path, ref length)) throw new Win32Exception();
        return path.ToString();
    }

    private async Task CloseDiscord(Edition target, bool force = false)
    {
        var token = operation.Token;
        token.ThrowIfCancellationRequested();
        if (!ProbeDiscord(target, process => process.CloseMainWindow())) return;
        var elapsed = Stopwatch.StartNew();
        // Once Apply starts closing Discord, let the close settle before restoring it on cancellation.
        var waitToken = force ? CancellationToken.None : token;
        while (true)
        {
            long milliseconds = elapsed.ElapsedMilliseconds;
            Action<Process> terminate = force && milliseconds >= 1500 && milliseconds < 5000
                ? (Action<Process>)(process => process.Kill()) : null;
            if (!ProbeDiscord(target, terminate)) return;
            if (milliseconds >= 5000) throw new InvalidOperationException(T("CloseDiscordManually"));
            await Task.Delay(150, waitToken);
        }
    }

    private sealed class DiscordLaunchIssue : InvalidOperationException
    {
        public readonly Edition Target;
        public DiscordLaunchIssue(Edition target, string message, Exception cause = null) : base(message, cause)
        { Target = target; }
    }

    private TimeSpan discordLaunchTimeout = TimeSpan.FromSeconds(12);
    private readonly System.Collections.Generic.Dictionary<string, Process> discordLaunches =
        new System.Collections.Generic.Dictionary<string, Process>(StringComparer.OrdinalIgnoreCase);

    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);

    private async Task OpenDiscord(Edition target, bool activate = false)
    {
        if (target.Name != "Phoenix" && target.StateKey(Path.Combine(repo, "dist", "patcher.js")) == "PatchIncomplete")
            throw PatchProblem(target, false, false, null, null);
        foreach (string folder in new System.Collections.Generic.List<string>(discordLaunches.Keys))
        {
            var process = discordLaunches[folder];
            if (!process.HasExited) continue;
            discordLaunches.Remove(folder);
            process.Dispose();
        }
        IntPtr existingWindow = IntPtr.Zero;
        Action<Process> findWindow = null;
        if (activate)
            findWindow = process => { if (existingWindow == IntPtr.Zero) existingWindow = process.MainWindowHandle; };
        bool alreadyRunning = ProbeDiscord(target, findWindow);
        if (alreadyRunning && !activate) return;
        if (existingWindow != IntPtr.Zero)
        {
            const int restore = 9;
            ShowWindowAsync(existingWindow, restore);
            SetForegroundWindow(existingWindow);
            return;
        }

        SetStatus("RestartingDiscord", target.Name);
        string updater = Path.Combine(target.Folder, "Update.exe");
        try
        {
            if (!discordLaunches.ContainsKey(target.Folder) && !DiscordUpdaterRunning(updater) &&
                (alreadyRunning || !ProbeDiscord(target)))
            {
                bool useUpdater = !target.OfficialPhoenix && target.Name != "Phoenix" && File.Exists(updater);
                var info = useUpdater
                    ? new ProcessStartInfo(updater, "--processStart " + QuoteArgument(Path.GetFileName(target.Executable)))
                        { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = target.Folder }
                    : new ProcessStartInfo(target.OfficialPhoenix ? Path.Combine(target.Folder, "Discord.exe") : target.Executable)
                        { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(target.Executable) };
                var launch = Process.Start(info);
                if (launch == null) throw new DiscordLaunchIssue(target, String.Format(T("DiscordLaunchFailed"), target.Name));
                discordLaunches.Add(target.Folder, launch);
            }
        }
        catch (Win32Exception error) { throw new DiscordLaunchIssue(target, String.Format(T("DiscordLaunchFailed"), target.Name), error); }

        var elapsed = Stopwatch.StartNew();
        var token = operation.IsCancellationRequested ? CancellationToken.None : operation.Token;
        // Windows can list a starting process before its executable path is readable.
        while (!ProbeDiscord(target, null, true))
        {
            TimeSpan remaining = discordLaunchTimeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                if (ProbeDiscord(target)) return;
                throw new DiscordLaunchIssue(target, String.Format(T("DiscordLaunchFailed"), target.Name));
            }
            await Task.Delay(remaining.TotalMilliseconds < 150 ? remaining : TimeSpan.FromMilliseconds(150), token);
        }
    }

    private static bool DiscordUpdaterRunning(string updater)
    {
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        var processes = Process.GetProcessesByName("Update");
        try
        {
            foreach (var process in processes)
                try
                {
                    if (process.SessionId != session) continue;
                    if (String.Equals(DiscordProcessPath(process), updater, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch (Win32Exception) { }
                catch (InvalidOperationException) { }
            return false;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    private Task RunDiscordStep(bool open, Edition edition = null)
    {
        return RunDiscordAction(open, edition, true);
    }

    private Task RunDiscordAction(bool open, Edition edition, bool activate)
    {
        var target = edition ?? SelectedTarget();
        if (target == null) { ReportNotice("ChooseEdition"); return Task.FromResult(0); }
        return InWorkflow(async () =>
        {
            target = ValidateEdition(target);
            if (open) await OpenDiscord(target, activate);
            else await CloseDiscord(target);
            ReportNotice(open ? "DiscordOpened" : "DiscordClosed", target.Name);
        }, false);
    }

    private async Task WithVerifiedInstaller(Func<string, Task> run)
    {
        var token = operation.Token;
        string directory = Path.Combine(Path.GetDirectoryName(preferencesFile), "installer");
        using (var file = await Task.Run(() => GetInstaller(directory, token), token))
        {
            token.ThrowIfCancellationRequested();
            await run(file.Name);
        }
    }

    private async Task<FileStream> GetInstaller(string directory, CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "VencordInstallerCli.exe");
        bool hadCache = File.Exists(file);
        if (hadCache)
        {
            var cached = TryOpenVerifiedInstaller(file);
            if (cached != null) return cached;
        }
        string unavailable = hadCache ? "InstallerIntegrity" : "InstallerOffline";
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(40));
                try { await DownloadInstaller(temp, deadline.Token); }
                catch (HttpRequestException) { throw new InvalidOperationException(T(unavailable)); }
                catch (OperationCanceledException)
                {
                    token.ThrowIfCancellationRequested();
                    throw new InvalidOperationException(T(unavailable));
                }
            }
            using (OpenVerifiedInstaller(temp)) { }
            token.ThrowIfCancellationRequested();
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
            return OpenVerifiedInstaller(file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private FileStream OpenVerifiedInstaller(string path)
    {
        var stream = TryOpenVerifiedInstaller(path);
        if (stream == null) throw new InvalidOperationException(T("InstallerIntegrity"));
        return stream;
    }

    private FileStream TryOpenVerifiedInstaller(string path)
    {
        // Le verrou interdit l’écriture et le remplacement jusqu’à la fin de la commande.
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (stream.Length > 0 && stream.Length <= InstallerSizeLimit &&
                String.Equals(HashStream(stream), installerDigest, StringComparison.OrdinalIgnoreCase))
                return stream;
        }
        catch { stream.Dispose(); throw; }
        stream.Dispose();
        return null;
    }

    private async Task DownloadInstaller(string temp, CancellationToken token)
    {
        using (var http = installerClient())
        using (var response = await http.GetAsync(InstallerUrl, HttpCompletionOption.ResponseHeadersRead, token))
        {
            response.EnsureSuccessStatusCode();
            using (var src = await response.Content.ReadAsStreamAsync())
            using (var dest = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, true))
            {
                byte[] buffer = new byte[8192];
                int read;
                while (true)
                {
                    try { read = await src.ReadAsync(buffer, 0, buffer.Length, token); }
                    catch (IOException error) { throw new HttpRequestException(error.Message, error); }
                    if (read == 0) break;
                    if (dest.Length + read > InstallerSizeLimit) throw new InvalidOperationException(T("InstallerIntegrity"));
                    await dest.WriteAsync(buffer, 0, read, token);
                }
            }
        }
    }
}
