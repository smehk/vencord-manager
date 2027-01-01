using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

internal sealed class CommandException : InvalidOperationException
{
    public readonly CommandResult Result;
    public readonly string Command;
    public CommandException(string message, CommandResult result, string command) : base(message)
    {
        Result = result;
        Command = command ?? "";
    }
}

// Turns an error into an explanation, a solution and a report that can be pasted in a chat.
internal sealed partial class Launcher
{
    private string lastCommand;

    private sealed class ErrorRule
    {
        public readonly string Code, Text;
        public readonly bool Retry;
        public readonly Regex Pattern;
        public ErrorRule(string code, string text, bool retry, string pattern)
        {
            Code = code; Text = text; Retry = retry;
            Pattern = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }

    private sealed class ErrorExplanation
    {
        public string Code, Meaning, Solution, Detail;
        public string ActionKey;
        public string FullDetail;
        public bool Retry, Known;
    }

    // First match wins: precise causes first, then the general rule of each tool. "exit:" and "cmd:" are added by ExplainError.
    private static readonly ErrorRule[] ErrorRules = {
        // Disk and files
        new ErrorRule("DSK-01", "DiskFull", true, @"ENOSPC|no space left|not enough (?:disk )?space|espace (?:disque )?insuffisant|0x80070070|exit:112\b"),
        new ErrorRule("DSK-02", "FileInUse", true, @"EBUSY|ETXTBSY|being used by another process|utilisé par un autre processus|resource busy|unlink of file|EPERM[^\r\n]*(?:rename|unlink|rmdir)|exit:32\b"),
        new ErrorRule("WIN-06", "Blocked", false, @"contains a virus|contient un virus|0x800700E1|potentially unwanted|blocked by (?:group policy|your administrator)|stratégie de groupe|AppLocker|exit:1260\b"),
        new ErrorRule("GIT-06", "GitAccess", false, @"Authentication failed|could not read (?:Username|Password)|Permission denied \(publickey"),
        new ErrorRule("DSK-03", "AccessDenied", true, @"EACCES|EPERM|access is denied|accès refusé|L['’]accès au chemin|access to the path|permission denied|0x80070005"),
        new ErrorRule("DSK-04", "LongPath", false, @"filename too long|ENAMETOOLONG|path too long|specified path, file name, or both are too long|trop longs?\b[^\r\n]*(?:caract|260)"),
        new ErrorRule("DSK-05", "DiskProblem", false, @"\bEIO\b|EROFS|read-only file system|cyclic redundancy|contrôle de redondance|0x80070017|input/output error"),
        // Internet
        new ErrorRule("NET-04", "Certificate", false, @"SSL certificate|CERT_(?:HAS|NOT|UNTRUSTED)|UNABLE_TO_(?:GET|VERIFY)|SELF_SIGNED|SEC_E_|certificate (?:has expired|verify failed)|SSL/TLS"),
        new ErrorRule("NET-05", "Proxy", false, @"proxy authentication|(?:HTTP|error:?|CONNECT tunnel failed, response) 407|ERR_INVALID_PROXY"),
        new ErrorRule("NET-01", "Offline", true, @"could not resolve host|ENOTFOUND|EAI_AGAIN|getaddrinfo|ENETUNREACH|EHOSTUNREACH|nom distant n['’]a pas pu être résolu|remote name could not be resolved|0x80072EE7"),
        new ErrorRule("NET-06", "RateLimit", true, @"rate limit|too many requests|(?:HTTP|error:?|status code)[ :]*429|ERR_PNPM_FETCH_429"),
        new ErrorRule("NET-07", "ServerDown", true, @"(?:returned error|HTTP|status code)[ :]*5\d\d|ERR_PNPM_FETCH_5\d\d|service unavailable|bad gateway"),
        new ErrorRule("NET-08", "NotOnline", false, @"repository not found|(?:returned error|HTTP|status code)[ :]*404|ERR_PNPM_FETCH_404|ERR_PNPM_NO_MATCHING_VERSION"),
        new ErrorRule("NET-02", "Unstable", true, @"ETIMEDOUT|ESOCKETTIMEDOUT|ERR_SOCKET_TIMEOUT|timed out|délai d['’]attente|ECONNRESET|ECONNREFUSED|ECONNABORTED|EPIPE|early EOF|RPC failed|connection (?:was )?(?:reset|refused|aborted)|unexpected disconnect|failed to connect|ERR_PNPM_META_FETCH_FAIL|envoi de la demande|sending the request|unable to access 'https?:|0x80072EE2|0x80072EFD"),
        // Plugins and build
        new ErrorRule("PLG-02", "Misplaced", true, @"reading 'replace'\)[^\r\n]*glob-plugins|Could not resolve ""\./userplugins/|No matching export in ""src[\\/]userplugins[^\r\n]*""default""|No loader is configured[^\r\n]*src[\\/]userplugins|must contain definePlugin|could not resolve entry point"),
        new ErrorRule("PLG-03", "PluginMissingFile", true, @"\[ERROR\] Could not resolve[^\r\n]*\s+src[\\/]userplugins"),
        new ErrorRule("PLG-01", "PluginCode", true, @"\[ERROR\][^\r\n]*\s+src[\\/]userplugins"),
        new ErrorRule("NOD-02", "Memory", true, @"heap out of memory|ENOMEM|not enough memory|mémoire insuffisante|cannot allocate memory|exit:134\b"),
        new ErrorRule("NOD-01", "NodeOld", false, @"ERR_PNPM_UNSUPPORTED_ENGINE|unsupported engine|requires (?:a )?Node(?:\.js)?\b"),
        new ErrorRule("PNP-04", "PnpmVersion", false, @"ERR_PNPM_BAD_PM_VERSION|configured to use v?\d[^\r\n]*pnpm|ERR_PNPM_OTHER_PM"),
        new ErrorRule("PNP-01", "Lockfile", true, @"ERR_PNPM_(?:OUTDATED_LOCKFILE|LOCKFILE|BROKEN_LOCKFILE|FROZEN_LOCKFILE|NO_LOCKFILE)"),
        new ErrorRule("PNP-02", "Corrupt", true, @"ERR_PNPM_TARBALL|EINTEGRITY|integrity check|Z_DATA_ERROR|Z_BUF_ERROR|unexpected end of (?:file|archive)|ERR_PNPM_BAD_TARBALL"),
        new ErrorRule("PNP-05", "Patch", false, @"ERR_PNPM_(?:PATCH|UNUSED_PATCH|INVALID_PATCH)|could not apply patch"),
        new ErrorRule("NOD-03", "Dependencies", true, @"MODULE_NOT_FOUND|ERR_MODULE_NOT_FOUND|cannot find (?:module|package)|ERR_PNPM_(?:MODULES|VIRTUAL_STORE|UNEXPECTED|NO_IMPORTER)|node_modules missing|\[ERROR\] Could not resolve ""[^./]"),
        // Git
        new ErrorRule("GIT-03", "GitLocked", true, @"index\.lock|shallow\.lock|another git process|unable to create '[^']*\.lock'"),
        new ErrorRule("GIT-01", "GitConflict", false, @"CONFLICT \(|would be overwritten|commit your changes or stash|needs merge|unmerged files|could not restore untracked"),
        new ErrorRule("GIT-02", "GitDiverged", false, @"not possible to fast-forward|diverging branches|divergent branches|refusing to merge unrelated"),
        new ErrorRule("GIT-04", "GitOwner", false, @"dubious ownership|safe\.directory"),
        new ErrorRule("GIT-05", "GitDamaged", false, @"not a git repository|bad object|object file[^\r\n]*is empty|loose object[^\r\n]*corrupt|index file corrupt|unable to read tree"),
        new ErrorRule("GIT-07", "GitBranch", false, @"no tracking information|couldn't find remote ref|unknown revision|detached HEAD|no upstream"),
        // Windows
        new ErrorRule("WIN-03", "Refused", true, @"exit:(?:1602|1223|-2147023673)\b|0x800704C7|canceled by the user|annulée par l['’]utilisateur"),
        new ErrorRule("WIN-04", "Reboot", false, @"exit:(?:3010|1641|350|3017)\b"),
        new ErrorRule("WIN-05", "OtherInstall", true, @"exit:1618\b|another installation is (?:already )?in progress"),
        new ErrorRule("WIN-07", "WrongFile", false, @"not a valid Win32|n['’]est pas une application Win32|0x800700C1|exit:(?:193|216)\b"),
        new ErrorRule("WIN-08", "Crashed", true, @"exit:(?:-1073741819|3221225477|-1073740791|3221226505|-1073741515|3221225781|-1073741701|3221225595|-1073741502|3221225794)\b"),
        new ErrorRule("WIN-01", "MissingTool", false, @"exit:9009\b|is not recognized as|n['’]est pas reconnu|tanınmıyor|spawn [^\r\n]*ENOENT|command not found"),
        new ErrorRule("WIN-09", "Stopped", true, @"exit:(?:-1073741510|3221225786|130)\b"),
        // General rule of each tool
        new ErrorRule("BLD-00", "BuildOther", true, @"cmd:pnpm (?:run )?build|\[ERROR\]"),
        new ErrorRule("PNP-00", "PnpmOther", true, @"cmd:pnpm|cmd:npm|ERR_PNPM_"),
        new ErrorRule("GIT-00", "GitOther", true, @"cmd:git\b"),
        new ErrorRule("WIN-00", "WingetOther", true, @"cmd:winget|0x8A15"),
        new ErrorRule("DIS-00", "InstallerOther", true, @"cmd:VencordInstaller")
    };

    private static string ErrorSource(Exception error)
    {
        string source = "";
        for (var current = error; current != null; current = current.InnerException) source += current.Message + "\n";
        var command = error as CommandException;
        if (command != null)
            source += "exit:" + command.Result.Code + "\ncmd:" + command.Command + "\n" + command.Result.Error + "\n" + command.Result.Output;
        return Regex.Replace(source, @"\x1B\[[0-9;]*[A-Za-z]", "").Replace("\r", "");
    }

    private ErrorExplanation ExplainError(Exception error)
    {
        var pnpm = error as PnpmSetupIssue;
        if (pnpm != null)
            return new ErrorExplanation { Code = "VCM-PNP-08", Meaning = pnpm.Message,
                Solution = String.Format(T("PnpmSetupRepairHelp"), pnpm.Version), ActionKey = "PnpmSetupRepair",
                Known = true, Detail = ErrorSource(pnpm.InnerException) };
        if (error is DiscordLaunchIssue)
            return new ErrorExplanation { Code = "VCM-DIS-03", Meaning = error.Message, Solution = T("DiscordLaunchHelp"),
                ActionKey = "DiscordLaunchRetry", Known = true, Detail = error.InnerException == null ? "" : error.InnerException.Message };
        var patch = error as PatchIssue;
        if (patch != null)
            return new ErrorExplanation { Code = "VCM-DIS-02", Meaning = patch.Message, Solution = T(patch.HelpKey),
                ActionKey = patch.ActionKey, Known = true, Detail = patch.InnerException == null ? "" : ErrorSource(patch.InnerException) };
        var command = error as CommandException;
        if (command != null && command.Result.Incomplete)
        {
            string incomplete = ErrorSource(error);
            return new ErrorExplanation { Code = "VCM-CMD-01", Meaning = error.Message, Solution = T("HelpOwn"),
                Known = true, Detail = UsefulLines(incomplete, 0),
                FullDetail = Redact((command.Result.Error + "\n" + command.Result.Output).Trim()) };
        }
        string own = Words.FindKey(language, error.Message);
        if (command == null && own == "InstallerIntegrity")
            return new ErrorExplanation { Code = "VCM-DIS-01", Meaning = error.Message, Solution = T("HelpInstallerIntegrity"), Retry = true, Known = true, Detail = "" };
        // The app's own messages already say what to do. Two of them only wrap a system error.
        if (command == null && own != null && own != "StartFailed" && own != "CommandFailed")
            return new ErrorExplanation { Code = "VCM-APP-" + own, Meaning = error.Message, Solution = T("HelpOwn"), Known = true, Detail = "" };

        string source = ErrorSource(error);
        if (command == null && (error is UnauthorizedAccessException || error is IOException) && FolderIsProtected())
        {
            var text = T("HelpFolderProtected").Split('\n');
            return new ErrorExplanation { Code = FolderProtectedCode, Meaning = text[0], Solution = text[1], Known = true, Detail = UsefulLines(source, 0) };
        }
        foreach (var rule in ErrorRules)
        {
            var match = rule.Pattern.Match(source);
            if (!match.Success) continue;
            var parts = T("Help" + rule.Text).Split('\n');
            return new ErrorExplanation { Code = "VCM-" + rule.Code, Meaning = parts[0], Solution = parts[1], Retry = rule.Retry,
                Known = !rule.Code.EndsWith("-00", StringComparison.Ordinal), Detail = UsefulLines(source, match.Index) };
        }
        var other = T(command == null ? "HelpUnknown" : "HelpCommand").Split('\n');
        return new ErrorExplanation { Code = command == null ? "VCM-GEN-00" : "VCM-CMD-00", Meaning = other[0], Solution = other[1],
            Detail = UsefulLines(source, source.Length) };
    }

    private const string FolderProtectedCode = "VCM-WIN-10";
    private Func<bool> folderProtection = ControlledFolderAccess;

    // Windows can stop unknown apps from writing in Documents. The app never works around it: the user decides.
    private bool FolderIsProtected()
    {
        string source = Path.Combine(repo, "src");
        return Directory.Exists(source) && folderProtection() && !CanWrite(source);
    }

    private static bool ControlledFolderAccess()
    {
        foreach (string key in new[] { @"SOFTWARE\Policies\Microsoft\Windows Defender", @"SOFTWARE\Microsoft\Windows Defender" })
        {
            try
            {
                using (var settings = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key + @"\Windows Defender Exploit Guard\Controlled Folder Access"))
                {
                    object value = settings == null ? null : settings.GetValue("EnableControlledFolderAccess");
                    if (value is int) return (int)value == 1;
                }
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
        return false;
    }

    private static bool CanWrite(string folder)
    {
        string probe = Path.Combine(folder, ".vcm-import-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(probe);
            // A refused creation does not always raise an error.
            if (!Directory.Exists(probe)) return false;
            Directory.Delete(probe);
            return true;
        }
        catch (UnauthorizedAccessException) { return false; }
        catch (IOException) { return false; }
    }

    private Button SecurityButton()
    {
        var button = new Button { Content = T("HelpOpenSecurity"), Style = (Style)window.Resources["Compact"], MinHeight = 32,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        button.Click += (s, e) =>
        {
            try { using (Process.Start(new ProcessStartInfo("windowsdefender://threat") { UseShellExecute = true })) { } }
            catch (System.ComponentModel.Win32Exception) { button.Content = T("HelpSecurityMissing"); }
        };
        ObserveControl(button);
        return button;
    }

    // The lines around the cause, or the last ones when no precise line says it.
    private static string UsefulLines(string source, int index)
    {
        var lines = source.Split('\n');
        int at = source.Substring(0, Math.Min(index, source.Length)).Count(letter => letter == '\n');
        bool precise = at < lines.Length && !Regex.IsMatch(lines[at], "^(?:exit|cmd):");
        var chosen = precise ? lines.Skip(Math.Max(0, at - 3)).Take(14) : lines.Skip(Math.Max(0, lines.Length - 18));
        return String.Join("\n", chosen.Where(line => line.Trim().Length != 0 && !Regex.IsMatch(line, "^(?:exit|cmd):")).Take(14));
    }

    private string ErrorReport(Exception error, ErrorExplanation help, string stage)
    {
        var command = error as CommandException;
        string facts = "Code : " + help.Code + (command == null ? "" : " (" + command.Command + ", exit " + command.Result.Code + ")") +
            "\nStep : " + stage +
            "\nManager " + AppVersion.ToString(3) + " | Vencord " + (String.IsNullOrEmpty(repoVersion) ? "?" : repoVersion) + " | " + WindowsName() +
            "\nGit " + ToolVersion("git") + " | Node " + ToolVersion("node") + " | " + language +
            "\n\n" + error.Message + "\n" + help.Detail;
        // The text must not close the code block, nor pass Discord's limit of 2000 characters.
        string intro = "**" + help.Meaning + "**\n" + help.Solution + "\n\n```\n";
        facts = Redact(facts).Replace("```", "'''").Trim();
        int room = 1900 - intro.Length;
        if (facts.Length > room) facts = facts.Substring(0, room) + "…";
        return intro + facts + "\n```";
    }

    private string Redact(string text)
    {
        foreach (string path in new[] { profile, profile.Replace('\\', '/'), profile.Replace("\\", "\\\\") })
            text = Regex.Replace(text, Regex.Escape(path), "%USERPROFILE%", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"(?i)([a-z]:[\\/]+Users[\\/]+)[^\\/\r\n:""']+", "$1<user>");
        foreach (string name in new[] { Environment.UserName, Path.GetFileName(profile), Environment.MachineName })
            if (!String.IsNullOrEmpty(name) && name.Length > 2)
                text = Regex.Replace(text, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", "<user>", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"(?<=://)[^/\s@]+@", "<secret>@");
        text = Regex.Replace(text, @"[\w.+-]+@(?:[\w-]+\.)+[A-Za-z]{2,}\b", "<email>");
        text = Regex.Replace(text, @"\b(?:gh[a-z]_\w{20,}|github_pat_\w{20,}|npm_\w{20,}|[\w-]{23,28}\.[\w-]{6,7}\.[\w-]{27,})", "<secret>");
        text = Regex.Replace(text, @"(?i)\b(authorization\s*[:=]\s*)(?:(?:bearer|basic)\s+)?\S+", "$1<secret>");
        return Regex.Replace(text, @"(?i)([\w-]*(?:token|password|passwd|secret|api[_-]?key)[\w-]*[""']?\s*[:=]\s*)(?:""[^""\r\n]*""|'[^'\r\n]*'|[^\s,;]+)", "$1<secret>");
    }

    private static string WindowsName()
    {
        try
        {
            using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                // Windows 11 still calls itself Windows 10 in the registry.
                int build = Int32.Parse((string)key.GetValue("CurrentBuild"));
                return "Windows " + (build >= 22000 ? "11" : "10") + " (" + build + ")";
            }
        }
        catch (Exception) { return "Windows"; }
    }

    private string ToolVersion(string name)
    {
        try
        {
            string path = FindTool(name);
            return path == null ? "absent" : FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "?";
        }
        catch (Exception) { return "?"; }
    }

    private void QueueErrorHelp(Exception error, string stage, Func<Task> run, bool requiresRepo)
    {
        window.Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (busy || openDialogs != 0 || !window.IsVisible) return;
            var help = ExplainError(error);
            if (help.FullDetail == null && error.Message.Length > 1000) help.FullDetail = Redact(error.Message);
            var command = error as CommandException;
            // A command typed by hand already shows its result in the console.
            if (command != null && command.Command.StartsWith("❯", StringComparison.Ordinal) && !help.Known) return;
            if (ShowErrorHelp(help, ErrorReport(error, help, stage)) && !busy)
            {
                var patch = error as PatchIssue;
                var launch = error as DiscordLaunchIssue;
                var pnpm = error as PnpmSetupIssue;
                if (pnpm != null) await InWorkflow(() => RepairSetupPnpm(pnpm), false);
                else if (launch != null) await RunDiscordAction(true, launch.Target, false);
                else if (patch != null) await InWorkflow(patch.Recover, false);
                else await InWorkflow(run, requiresRepo);
            }
        }), DispatcherPriority.Background);
    }

    // Returns true when the user wants to try again.
    private bool ShowErrorHelp(ErrorExplanation help, string report)
    {
        var body = new StackPanel();
        var title = DialogHeading(help.Meaning);
        body.Children.Add(title);

        var solution = new StackPanel();
        var label = DialogText(T("HelpSolution"), 12, "Good");
        label.FontWeight = FontWeights.SemiBold;
        solution.Children.Add(label);
        var steps = DialogText(help.Solution, 14, "Text");
        steps.Margin = new Thickness(0, 4, 0, 0);
        solution.Children.Add(steps);
        if (help.Code == FolderProtectedCode)
        {
            // Several copies can exist: show which one has to be allowed.
            string program;
            using (var self = Process.GetCurrentProcess()) program = self.MainModule.FileName;
            var path = DialogText(program, 12, "Muted");
            path.FontFamily = new FontFamily("Consolas");
            path.FlowDirection = FlowDirection.LeftToRight;
            path.HorizontalAlignment = HorizontalAlignment.Left;
            path.Margin = new Thickness(0, 8, 0, 0);
            solution.Children.Add(path);
            solution.Children.Add(SecurityButton());
        }
        body.Children.Add(ImportWell(solution));

        var header = new DockPanel { Margin = new Thickness(0, 16, 0, 8) };
        var copy = new Button { Content = T("HelpCopy"), Style = (Style)window.Resources["Compact"], MinHeight = 32 };
        copy.Click += (s, e) =>
        {
            try { Clipboard.SetText(report); copy.Content = T("Copied"); }
            catch (ExternalException) { copy.Content = T("ClipboardError"); }
        };
        ObserveControl(copy);
        DockPanel.SetDock(copy, Dock.Right);
        header.Children.Add(copy);
        var hint = DialogText(T("HelpReport"), 12, "Muted");
        hint.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(hint);
        body.Children.Add(header);
        // The whole report is visible, so nothing is shared without being seen.
        var preview = new TextBox { Text = String.IsNullOrWhiteSpace(help.FullDetail) ? report : report + "\n\n" + help.FullDetail,
            IsReadOnly = true, IsReadOnlyCaretVisible = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 150, FontSize = 11,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), FlowDirection = FlowDirection.LeftToRight,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        preview.SetResourceReference(Control.ForegroundProperty, "Muted");
        AutomationProperties.SetName(preview, T("HelpReport"));
        var well = ImportWell(preview);
        well.Margin = new Thickness();
        body.Children.Add(well);
        string action = help.ActionKey ?? (help.Retry ? "HelpRetry" : null);
        return ShowDialogCard(body, help.Meaning, action, null, "HelpClose") == action;
    }
}
