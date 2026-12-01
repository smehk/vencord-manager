using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class Launcher
{
    private const string InstallerUrl = "https://github.com/Vencord/Installer/releases/latest/download/VencordInstallerCli.exe";

    private Edition ValidateEdition(Edition selected)
    {
        var current = FindEdition(selected.Name, selected.Folder, Path.GetFileNameWithoutExtension(selected.Executable));
        if (current == null) throw new InvalidOperationException(T("MissingDiscord"));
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

    private async Task ChangeInstallation(Edition selected, bool remove, bool wasRunning = false, bool closeAndReopen = true)
    {
        NeedRepo();
        var target = ValidateEdition(selected);
        string expected = Path.Combine(repo, "dist", "patcher.js");
        if (!remove && !File.Exists(expected)) throw new InvalidOperationException(T("BuildFirst"));
        if (target.Patched && target.Patcher == null) throw new InvalidOperationException(T("PatchUnknown"));
        if (remove && !target.Patched) { ReportNotice("AlreadyUninstalled"); return; }

        bool restart = false;
        ExceptionDispatchInfo failure = null;
        try
        {
            SetStatus(remove ? "Uninjecting" : "InstallingEdition", remove ? null : target.Name);
            string installer = await GetInstaller();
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
            var info = CommandInfo(installer, (remove ? "--uninstall" : "--install") + " --location " + QuoteArgument(target.Folder), profile);
            info.EnvironmentVariables["VENCORD_USER_DATA_DIR"] = repo;
            info.EnvironmentVariables["VENCORD_DEV_INSTALL"] = "1";
            operation.Token.ThrowIfCancellationRequested();
            if (ProbeDiscord(target)) throw new InvalidOperationException(T("CloseDiscordManually"));
            AddLine(T(remove ? "Uninjecting" : "Injecting") + " · " + target.Name);
            var result = await RunProcess(info, true, false);
            var actual = ValidateEdition(target);
            bool matches = remove ? !actual.Patched && File.Exists(Path.Combine(actual.Resources, "app.asar")) :
                actual.Patched && String.Equals(actual.Patcher, expected, StringComparison.OrdinalIgnoreCase);
            if (result.Code != 0 || !matches) throw new CommandException(T("InstallerFailed"), result, "VencordInstallerCli");
            ReportNotice(remove ? "UninstallVerified" : "InstallVerified", target.Name);
            if (!remove)
            {
                restart |= wasRunning;
                SetStatus("Applied", target.Name);
            }
        }
        catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }

        try
        {
            if (restart)
            {
                try { await OpenDiscord(ValidateEdition(target)); }
                catch (IOException) { DiscordRestartWarning(); }
                catch (Win32Exception) { DiscordRestartWarning(); }
                catch (InvalidOperationException) { DiscordRestartWarning(); }
            }
            if (failure != null) failure.Throw();
        }
        finally
        {
            FindTargets();
            RenderTargets();
        }
    }

    private void DiscordRestartWarning()
    {
        ReportNotice("RestartFailed");
        SetStatus("DoneWarning");
    }

    private bool ProbeDiscord(Edition target, Action<Process> action = null)
    {
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        string root = target.Folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(target.Executable));
        bool found = false;
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.SessionId != session || !process.MainModule.FileName.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(T("OtherDiscordProcess"));
                    found = true;
                }
                catch (Win32Exception)
                {
                    if (process.HasExited) continue;
                    throw new InvalidOperationException(T("OtherDiscordProcess"));
                }
                catch (InvalidOperationException)
                {
                    if (process.HasExited) continue;
                    throw new InvalidOperationException(T("OtherDiscordProcess"));
                }
            }
            if (action != null)
                foreach (var process in processes)
                {
                    try { if (!process.HasExited) action(process); }
                    catch (InvalidOperationException) { if (!process.HasExited) throw; }
                    catch (Win32Exception) { if (!process.HasExited) throw; }
                }
            return found;
        }
        finally { foreach (var process in processes) process.Dispose(); }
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

    private async Task OpenDiscord(Edition target, bool show = false)
    {
        // Starting Discord again brings its existing window to the front, even from the notification area.
        if (ProbeDiscord(target) && !show) return;
        string updater = Path.Combine(target.Folder, "Update.exe");
        if (File.Exists(updater))
        {
            try
            {
                using (var launch = Process.Start(new ProcessStartInfo(updater, "--processStart " + QuoteArgument(Path.GetFileName(target.Executable)))
                {
                    UseShellExecute = false, WorkingDirectory = target.Folder
                }))
                    if (launch != null && (!await Task.Run(() => launch.WaitForExit(3000)) || launch.ExitCode == 0)) return;
            }
            catch (Win32Exception) { }
            if (ProbeDiscord(target) && !show) return;
        }
        using (Process.Start(new ProcessStartInfo(target.Executable)
        {
            UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(target.Executable)
        })) { }
    }

    private Task RunDiscordStep(bool open, Edition edition = null)
    {
        var target = edition ?? SelectedTarget();
        if (target == null) { ReportNotice("ChooseEdition"); return Task.FromResult(0); }
        return InWorkflow(async () =>
        {
            target = ValidateEdition(target);
            if (open) await OpenDiscord(target, true);
            else await CloseDiscord(target);
            ReportNotice(open ? "DiscordOpened" : "DiscordClosed", target.Name);
        }, false);
    }

    private async Task<string> GetInstaller()
    {
        string directory = Path.Combine(Path.GetDirectoryName(preferencesFile), "installer");
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "VencordInstallerCli.exe");
        bool cached = IsExecutable(file);
        if (cached && File.GetLastWriteTimeUtc(file) >= DateTime.UtcNow.AddDays(-7)) return file;
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var token = operation.Token;
        try
        {
            AddLine(T("InstallerDownload"));
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var http = new HttpClient())
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(40));
                http.DefaultRequestHeaders.UserAgent.ParseAdd("VencordManager");
                using (var response = await http.GetAsync(InstallerUrl, HttpCompletionOption.ResponseHeadersRead, deadline.Token))
                {
                    response.EnsureSuccessStatusCode();
                    using (var src = await response.Content.ReadAsStreamAsync())
                    using (var dest = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, true))
                    {
                        byte[] buffer = new byte[8192];
                        int read;
                        while ((read = await src.ReadAsync(buffer, 0, buffer.Length, deadline.Token)) != 0)
                        {
                            if (dest.Length + read > 64 * 1024 * 1024) throw new IOException();
                            await dest.WriteAsync(buffer, 0, read, deadline.Token);
                        }
                    }
                }
            }
            if (!IsExecutable(temp)) throw new IOException();
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
            return file;
        }
        catch (Exception error)
        {
            if (!(error is HttpRequestException || error is IOException || error is OperationCanceledException)) throw;
            token.ThrowIfCancellationRequested();
            if (!cached) throw new InvalidOperationException(T("InstallerOffline"));
            AddLine(T("InstallerCached"));
            return file;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static bool IsExecutable(string path)
    {
        if (!File.Exists(path)) return false;
        using (var stream = File.OpenRead(path))
            return stream.Length > 1024 && stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
    }
}
