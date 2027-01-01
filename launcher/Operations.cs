using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FilePath = System.IO.Path;

internal sealed partial class Launcher
{
    private static readonly Regex ManualInstaller = new Regex(
        @"^\s*pnpm(?:\.cmd|\.exe)?\s+(?:(?:run|run-script)\s+)?(inject|uninject)\s*$", RegexOptions.IgnoreCase);
    private static readonly Regex InstallerFailure = new Regex(@"(?m)^Something went wrong\. Please check the logs above\.\s*$");
    private const string StashLabel = "Vencord Manager backup ";
    private bool repoValid, repoGit, preferenceNotice;
    private string repoVersion, pnpmPin;
    private bool installerWriting;
    private string noticeKey, noticeDetail;

    private static string FullLocalPath(string path)
    {
        try
        {
            if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")) return null;
            return FilePath.GetFullPath(path);
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (PathTooLongException) { return null; }
        catch (SecurityException) { return null; }
    }

    private static void WriteAtomic(string filename, string[] values)
    {
        string temp = filename + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(temp, values);
            if (File.Exists(filename)) File.Replace(temp, filename, null);
            else File.Move(temp, filename);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private void InitializeOperations()
    {
        View<Button>("FullSetup").Click += async (s, e) => await RunFullSetup();
        View<Button>("RetrySetup").Click += async (s, e) => await RunFullSetup();
        window.ContentRendered += StartFirstSetup;
        View<Button>("TerminalButton").Click += (s, e) => OpenTerminal();
        View<Button>("StopCommand").Click += (s, e) => CancelOperation();
        View<Button>("FinishInput").Click += async (s, e) => { if (!await SendToProcess("", true)) ReportNotice("NoInput"); };
        View<Button>("UpdateAll").Click += async (s, e) => await UpdateEverything();
        View<Button>("SaveWork").Click += async (s, e) => await InWorkflow(() => SaveLocalChanges());
        View<Button>("RestoreWork").Click += async (s, e) => await InWorkflow(RestoreLatest);
        View<Button>("UpdateOnly").Click += async (s, e) => await InWorkflow(SyncRemote);
        View<Button>("InjectOnly").Click += async (s, e) => await ApplyEdition(false);
        View<Button>("CloseDiscordStep").Click += async (s, e) => await RunDiscordStep(false);
        View<Button>("OpenDiscordStep").Click += async (s, e) => await RunDiscordStep(true);
        View<Button>("CheckTools").Click += async (s, e) => await InWorkflow(() => CheckTools(), false);
        View<Button>("SetupAll").Click += async (s, e) => await InWorkflow(() => SetupTools("all"), false);
        View<Button>("SetupGit").Click += async (s, e) => await InWorkflow(() => SetupTools("git"), false);
        View<Button>("SetupNode").Click += async (s, e) => await InWorkflow(() => SetupTools("node"), false);
        View<Button>("SetupPnpm").Click += async (s, e) => await InWorkflow(() => SetupTools("pnpm"), false);
        var legacy = View<CheckBox>("LegacyEncoding");
        legacy.IsChecked = legacyCodePage == 850;
        legacy.Click += (s, e) => { legacyCodePage = legacy.IsChecked == true ? 850 : 1252; SavePreferences(); };
        window.SourceInitialized += (s, e) => FitWindow();
        window.DpiChanged += (s, e) =>
        {
            // This event also bubbles up from each animated effect as it is created: only the window itself matters.
            if (ReferenceEquals(e.OriginalSource, window)) window.Dispatcher.BeginInvoke(new Action(FitWindow));
        };
        // The window cannot be resized by hand, so it must fit again on another screen or after a scale change.
        // Waits for the end of a drag: resizing a window while it is being moved makes it jump.
        var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        settle.Tick += (s, e) =>
        {
            if (System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None) return;
            settle.Stop();
            if (window.WindowState == WindowState.Normal && CurrentWorkArea() != fittedArea) FitWindow();
        };
        EventHandler displayChanged = (s, e) => window.Dispatcher.BeginInvoke(new Action(settle.Start));
        window.LocationChanged += (s, e) => { if (fittedArea != System.Drawing.Size.Empty) settle.Start(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += displayChanged;
        window.Closed += (s, e) => { settle.Stop(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= displayChanged; };
        window.StateChanged += (s, e) => UpdateStatus();
        window.SizeChanged += (s, e) => AdaptLayout(window.ActualWidth);
        View<ItemsControl>("PluginList").SizeChanged += (s, e) => View<ItemsControl>("PluginList").Tag = e.NewSize.Width < 680 ? 1 : 2;
        if (preferenceNotice) ReportNotice("PreferencesRecovered");
    }

    private System.Drawing.Size fittedArea;

    private System.Drawing.Size CurrentWorkArea()
    {
        return System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea.Size;
    }

    // The size is fixed. It only shrinks on a screen too small to show the whole window.
    private void FitWindow()
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        fittedArea = area.Size;
        var dpi = VisualTreeHelper.GetDpi(window);
        window.Width = Math.Min(1120, area.Width / dpi.DpiScaleX);
        window.Height = Math.Min(735, area.Height / dpi.DpiScaleY);
        AdaptLayout(window.Width);
        window.Left = Math.Max(area.Left / dpi.DpiScaleX, Math.Min(window.Left, area.Right / dpi.DpiScaleX - window.Width));
        window.Top = Math.Max(area.Top / dpi.DpiScaleY, Math.Min(window.Top, area.Bottom / dpi.DpiScaleY - window.Height));
    }

    private void AdaptLayout(double width)
    {
        sidebarWidth = width < 880 ? 232 : 296;
        ((ColumnDefinition)window.FindName("SidebarColumn")).Width = new GridLength(currentPage == "Home" ? sidebarWidth : 0);
        View<FrameworkElement>("MainViews").Margin = width < 880 ? new Thickness(16, 16, 16, 12) : new Thickness(24, 16, 24, 16);
    }

    private void TranslateOperations()
    {
        foreach (string name in new[] { "FullSetup", "RetrySetup", "StopCommand", "FinishInput", "UpdateAll", "SaveWork", "RestoreWork", "UpdateOnly",
            "InjectOnly", "CloseDiscordStep", "OpenDiscordStep", "CheckTools", "SetupAll", "SetupGit", "SetupNode", "SetupPnpm" })
            View<Button>(name).Content = T(name);
        foreach (string name in new[] { "ToolsTitle", "ToolsHint", "EncodingTitle", "EncodingHint", "StepTitle", "ChangesTitle", "AdvancedTitle", "TerminalHint", "UninjectLabel", "UpdateAllHint", "SetupSeparate" })
            View<TextBlock>(name).Text = T(name);
        View<TextBox>("PluginSearch").Tag = T("PluginSearch");
        AutomationProperties.SetName(View<TextBox>("PluginSearch"), T("PluginSearch").TrimEnd('…'));
        View<TextBlock>("TerminalLabel").Text = T("TerminalButton");
        AutomationProperties.SetName(View<Button>("TerminalButton"), T("TerminalButton"));
        AutomationProperties.SetName(View<Button>("Uninject"), T("UninjectLabel"));
        AutomationProperties.SetName(View<Button>("Install"), T("InstallText"));
        AutomationProperties.SetName(View<Button>("SelfUpdate"), T("SelfText"));
        AutomationProperties.SetName(View<Button>("Pull"), T("PullText"));
        AutomationProperties.SetName(View<CheckBox>("LegacyEncoding"), T("EncodingTitle"));
        UpdateSetupControls();
        UpdateLogNotice();
        RefreshBackupHint();
        UpdateNotice();
    }

    private void ReportNotice(string key, string detail = null)
    {
        noticeKey = key;
        noticeDetail = detail;
        UpdateNotice();
        AddLine(T(key) + (detail == null ? "" : " " + detail));
    }

    // Good news is green. Anything else keeps the warning color.
    private static readonly string[] GoodNotices = {
        "InstallVerified", "UninstallVerified", "AlreadyUninstalled", "DiscordOpened", "DiscordClosed", "BackupSaved", "BackupRestored",
        "PluginImportDone", "PluginReactivated", "ReleaseCurrent", "ReleaseFound", "SetupReady", "ToolReady", "ToolsReady"
    };

    private void UpdateNotice()
    {
        foreach (string name in new[] { "ConsoleNotice", "PluginNotice", "SettingsNotice" })
        {
            var notice = View<TextBox>(name);
            notice.Text = noticeKey == null ? "" : T(noticeKey) + (noticeDetail == null ? "" : " " + noticeDetail);
            if (name == "PluginNotice" && !String.IsNullOrEmpty(pluginInventoryNotice))
                notice.Text = (notice.Text + " " + T(pluginInventoryNotice)).Trim();
            bool warned = name == "PluginNotice" && !String.IsNullOrEmpty(pluginInventoryNotice);
            notice.SetResourceReference(Control.ForegroundProperty, GoodNotices.Contains(noticeKey) && !warned ? "Good" : "Warning");
            notice.Visibility = notice.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            System.Windows.Automation.AutomationProperties.SetName(notice, T("NoticeDetail"));
        }
    }

    private void UpdateOperationControls(bool hasTarget)
    {
        UpdateSetupControls();
        View<Button>("TerminalButton").IsEnabled = !busy && FullLocalPath(repo) != null;
        var cancel = operation ?? importReadCancellation;
        View<Button>("StopCommand").Visibility = cancel != null ? Visibility.Visible : Visibility.Collapsed;
        View<Button>("StopCommand").IsEnabled = cancel != null && !cancel.IsCancellationRequested && !installerWriting;
        View<Button>("FinishInput").Visibility = activeProcess != null ? Visibility.Visible : Visibility.Collapsed;
        foreach (string name in new[] { "CheckTools", "SetupAll", "SetupGit", "SetupNode", "SetupPnpm" }) View<Button>(name).IsEnabled = !busy;
        foreach (string name in new[] { "SaveWork", "RestoreWork", "UpdateOnly" }) View<Button>(name).IsEnabled = !busy && repoValid && repoGit;
        View<Button>("UpdateAll").IsEnabled = !busy && repoValid && repoGit && hasTarget;
        View<Button>("InjectOnly").IsEnabled = !busy && repoValid && hasTarget;
        View<Button>("CloseDiscordStep").IsEnabled = View<Button>("OpenDiscordStep").IsEnabled = !busy && hasTarget;
    }

    private async void CancelOperation()
    {
        var current = operation ?? importReadCancellation;
        if (current == null || current.IsCancellationRequested || installerWriting) return;
        View<Button>("StopCommand").IsEnabled = false;
        try { await Task.Run(() => current.Cancel()); }
        catch (ObjectDisposedException) { }
    }

    private async Task<bool> SendToProcess(string value, bool eof)
    {
        var process = activeProcess;
        var current = operation;
        if (process == null || current == null) return false;
        try { return await process.Send(value, eof, current.Token); }
        catch (OperationCanceledException) { return false; }
    }

    private static string UserPath()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return String.Join(";", new[] { Environment.GetEnvironmentVariable("Path"),
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine),
            FilePath.Combine(roaming, "npm"), FilePath.Combine(local, "Microsoft", "WindowsApps"),
            FilePath.Combine(programs, "nodejs"), FilePath.Combine(programs, "Git", "cmd") });
    }

    private string FindTool(string name)
    {
        foreach (string directory in UserPath().Split(';'))
        {
            string root = FullLocalPath(Environment.ExpandEnvironmentVariables(directory.Trim().Trim('"')));
            if (root == null || InsideRepo(root)) continue;
            foreach (string extension in new[] { ".exe", ".cmd" })
            {
                string candidate = FilePath.Combine(root, name + extension);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private bool InsideRepo(string directory)
    {
        string root = FullLocalPath(repo);
        if (root == null) return false;
        root = root.TrimEnd('\\');
        directory = directory.TrimEnd('\\');
        return String.Equals(directory, root, StringComparison.OrdinalIgnoreCase)
            || directory.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private string NeedTool(string name)
    {
        string tool = FindTool(name);
        if (tool == null) throw new InvalidOperationException(String.Format(T("MissingTool"), name));
        return tool;
    }

    private void NeedRepo()
    {
        if (!repoValid) throw new InvalidOperationException(T("InvalidVencord"));
    }

    private static string QuoteArgument(string value)
    {
        return "\"" + Regex.Replace(value, @"(\\*)""|(\\+)$", match =>
            match.Groups[1].Success ? match.Groups[1].Value + match.Groups[1].Value + "\\\"" :
            match.Value + match.Value) + "\"";
    }

    private ProcessStartInfo CommandInfo(string executable, string args, string workingDirectory)
    {
        var encoding = Encoding.GetEncoding(65001, EncoderFallback.ReplacementFallback, new LegacyBytes(legacyCodePage));
        var info = new ProcessStartInfo(executable, args)
        {
            WorkingDirectory = workingDirectory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = encoding, StandardErrorEncoding = encoding
        };
        info.EnvironmentVariables["PATH"] = UserPath();
        return info;
    }

    private async Task<CommandResult> RunProcess(ProcessStartInfo info, bool showOutput, bool cancelable = true)
    {
        var token = cancelable ? operation.Token : CancellationToken.None;
        installerWriting = !cancelable;
        UpdateOperationControls(SelectedTarget() != null);
        int generation;
        lock (outputLock) generation = ++outputGeneration;
        try
        {
            var result = await Task.Run(() => CommandProcess.Run(info, token, process =>
            {
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    lock (outputLock) if (generation != outputGeneration) return;
                    activeProcess = cancelable ? process : null;
                    UpdateOperationControls(SelectedTarget() != null);
                }));
            }, (stream, text) => { if (showOutput) QueueOutput(generation, stream, text); }));
            result.Output = TerminalText.Plain(result.Output);
            if (result.Incomplete) throw new CommandException(T("LingeringProcess"), result, lastCommand ?? FilePath.GetFileName(info.FileName));
            return result;
        }
        catch (Win32Exception error) { throw new InvalidOperationException(T("StartFailed") + " " + error.Message); }
        finally
        {
            CompleteOutput();
            installerWriting = false;
            activeProcess = null;
            UpdateOperationControls(SelectedTarget() != null);
        }
    }

    private async Task<CommandResult> Tool(string name, string[] args, bool showOutput, string directory = null)
    {
        string tool = NeedTool(name);
        lastCommand = name + " " + String.Join(" ", args);
        if (showOutput) AddLine("❯ " + name + " " + String.Join(" ", args));
        string workingDirectory = directory ?? repo;
        ProcessStartInfo info;
        if (tool.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            info = CommandInfo(FilePath.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /v:off /s /c \"chcp 65001 >nul & \"%VCM_TOOL%\" " +
                String.Join(" ", args.Select(arg => QuoteArgument(arg))) + "\"", workingDirectory);
            info.EnvironmentVariables["VCM_TOOL"] = tool;
        }
        else info = CommandInfo(tool, String.Join(" ", args.Select(QuoteArgument)), workingDirectory);
        info.EnvironmentVariables["NoDefaultCurrentDirectoryInExePath"] = "1";
        info.EnvironmentVariables["PATH"] = String.Join(";", UserPath().Split(';').Where(item =>
        {
            var directoryPath = FullLocalPath(Environment.ExpandEnvironmentVariables(item.Trim().Trim('"')));
            return directoryPath != null && !InsideRepo(directoryPath);
        }));
        if (name == "pnpm" && !String.IsNullOrEmpty(pnpmPin) && args.Length > 0
            && (args[0] == "install" || args[0] == "build"))
            info.EnvironmentVariables["pnpm_config_pm_on_fail"] = "download";
        if (name == "git")
        {
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            info.EnvironmentVariables["GIT_MERGE_AUTOEDIT"] = "no";
        }
        return await RunProcess(info, showOutput);
    }

    private async Task RunTool(string status, string name, params string[] args)
    {
        SetStatus(status);
        var result = await Tool(name, args, true);
        CheckResult(result);
    }

    private void CheckResult(CommandResult result)
    {
        if (result.Code != 0) throw new CommandException(T("CommandFailed") + " (" + result.Code + ")", result, lastCommand);
    }

    private string FindGitCmd()
    {
        var git = FindTool("git");
        if (git != null)
        {
            var folder = Directory.GetParent(git);
            for (int level = 0; folder != null && level < 3; level++, folder = folder.Parent)
            {
                string candidate = FilePath.Combine(folder.FullName, "git-cmd.exe");
                if (File.Exists(candidate)) return candidate;
            }
        }

        foreach (string root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            FilePath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")
        })
        {
            if (String.IsNullOrEmpty(root)) continue;
            string candidate = FilePath.Combine(root, "Git", "git-cmd.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private void OpenTerminal()
    {
        if (!Directory.Exists(repo)) { ReportNotice("MissingRepo"); return; }
        try
        {
            string gitCmd = FindGitCmd();
            string cmd = FilePath.Combine(Environment.SystemDirectory, "cmd.exe");
            var info = new ProcessStartInfo(gitCmd ?? cmd, gitCmd == null ? "/d /k chcp 65001" : "")
            {
                WorkingDirectory = repo, UseShellExecute = gitCmd == null
            };
            if (gitCmd != null) info.EnvironmentVariables["ComSpec"] = cmd;
            using (Process.Start(info)) { }
        }
        catch (Win32Exception error) { ReportNotice("StartFailed", error.Message); }
    }

    private async Task RunRaw(string value)
    {
        AddLine("❯ " + value);
        lastCommand = "❯ " + value;
        var info = CommandInfo(FilePath.Combine(Environment.SystemDirectory, "cmd.exe"),
            "/d /v:off /s /c \"chcp 65001 >nul & " + value + "\"", repo);
        var result = await RunProcess(info, true);
        if (InstallerFailure.IsMatch(result.Error)) throw new CommandException(T("InstallerFailed"), result, lastCommand);
        CheckResult(result);
    }

    private async Task VerifyNode()
    {
        var report = await Tool("node", new[] { "--version" }, false, profile);
        int major;
        if (report.Code != 0 || !Int32.TryParse(report.Output.Trim().TrimStart('v').Split('.')[0], out major) || major < 22)
            throw new InvalidOperationException(T("NodeVersion"));
    }

    private async Task BuildVencord()
    {
        NeedRepo();
        NeedTool("pnpm");
        await VerifyNode();
        if (!Directory.Exists(FilePath.Combine(repo, "node_modules"))) await InstallDependencies();
        await BuildWithRecovery();
    }

    private async Task InstallDependencies()
    {
        NeedRepo();
        NeedTool("pnpm");
        await VerifyNode();
        await RunTool("Installing", "pnpm", "install");
    }

    private async Task CheckTools(bool reportReady = true)
    {
        var missing = new List<string>();
        foreach (string tool in new[] { "git", "node", "pnpm" })
        {
            if (FindTool(tool) == null) { missing.Add(tool); continue; }
            var check = await Tool(tool, new[] { "--version" }, false, profile);
            if (check.Code != 0) missing.Add(tool);
            else AddLine(tool + "  " + check.Output.Trim());
        }
        if (missing.Count != 0) throw new InvalidOperationException(String.Format(T("MissingTools"), String.Join(", ", missing)));
        await VerifyNode();
        if (reportReady) ReportNotice("ToolsReady");
    }

    private async Task SetupTools(string tool)
    {
        if (!Confirm(T("SetupQuestion"))) { SetStatus("Canceled"); return; }
        await EnsureTools(tool, false);
        if (tool == "all") await CheckTools();
        else if (!await ToolAvailable(tool)) throw new InvalidOperationException(T("ToolsRestart"));
        else ReportNotice("ToolReady", tool);
    }

    private async Task<bool> ToolAvailable(string name)
    {
        if (FindTool(name) == null) return false;
        return (await Tool(name, new[] { "--version" }, false, profile)).Code == 0;
    }

    private async Task EnsureTools(string tool, bool silent)
    {
        RefreshProcessPath();
        if ((tool == "all" || tool == "git") && !await ToolAvailable("git"))
            await Winget("Git.Git", silent);
        if (tool == "all" || tool == "node")
        {
            bool install = FindTool("node") == null;
            if (!install)
                try { await VerifyNode(); }
                catch (InvalidOperationException) { install = true; }
            if (install) await Winget("OpenJS.NodeJS.LTS", silent);
        }
        if ((tool == "all" || tool == "pnpm") && !await ToolAvailable("pnpm"))
        {
            await VerifyNode();
            string version = String.IsNullOrEmpty(pnpmPin) ? "latest" : pnpmPin;
            await InstallPnpmVersion(version);
        }
        if (tool == "node") await VerifyNode();
    }

    private async Task InstallPnpmVersion(string version)
    {
        CheckResult(await Tool("npm", new[] { "install", "--global", "pnpm@" + version }, true, profile));
        RefreshProcessPath();
    }

    private async Task Winget(string id, bool silent)
    {
        if (FindTool("winget") == null) throw new InvalidOperationException(T("MissingWinget"));
        var args = new List<string> { "install", "--id", id, "--exact", "--source", "winget",
            "--accept-source-agreements", "--accept-package-agreements", "--disable-interactivity" };
        if (silent) args.Add("--silent");
        CheckResult(await Tool("winget", args.ToArray(), true, profile));
        RefreshProcessPath();
    }

    private void ReadRepoMetadata()
    {
        repoValid = false;
        repoVersion = pnpmPin = null;
        repoGit = HasGit();
        if (!HasPackage()) return;
        try
        {
            string package = FilePath.Combine(repo, "package.json");
            if (new FileInfo(package).Length > 1024 * 1024) return;
            var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(package));
            object name, version, manager, scripts;
            if (data == null || !data.TryGetValue("name", out name) || !String.Equals(name as string, "vencord", StringComparison.OrdinalIgnoreCase)
                || !data.TryGetValue("scripts", out scripts)) return;
            var commands = scripts as Dictionary<string, object>;
            if (commands == null || !commands.ContainsKey("build") || !commands.ContainsKey("inject") || !commands.ContainsKey("uninject")) return;
            repoValid = true;
            if (data.TryGetValue("version", out version)) repoVersion = version as string;
            if (data.TryGetValue("packageManager", out manager))
            {
                var pin = Regex.Match(manager as string ?? "", @"^pnpm@(\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?)");
                if (pin.Success) pnpmPin = pin.Groups[1].Value;
            }
        }
        catch (IOException) { ReportNotice("RepoReadError"); }
        catch (UnauthorizedAccessException) { ReportNotice("RepoReadError"); }
        catch (ArgumentException) { ReportNotice("RepoReadError"); }
        catch (InvalidOperationException) { ReportNotice("RepoReadError"); }
    }
}
