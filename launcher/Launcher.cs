using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed partial class Launcher
{
    private readonly string profile;
    private string repo;
    private readonly Window window;
    private readonly RichTextBox log;
    private readonly TextBox input;
    private readonly ListBox targets;
    private readonly ListBox languages;
    private CommandProcess activeProcess;
    private CancellationTokenSource operation;
    private int legacyCodePage = 1252;
    private readonly string preferencesFile;
    private bool busy;
    private bool firstSetupCompleted;
    private bool autoStash = true;
    private bool clearBefore;
    private bool warnBeforeClosingDiscord = true;
    private bool closeAfterTask;
    private readonly List<string> history = new List<string>();
    private int historyIndex;
    private string commandDraft = "";
    private string language = "fr";
    private string statusKey = "Ready";
    private string statusEdition;

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--apply-release") { ApplyStagedRelease(args); return; }
        // Le premier lancement conserve cet événement jusqu'à la fermeture.
        bool first;
        using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset,
            @"Local\smehk.VencordManager.Activate", out first))
        {
            if (!first) { activate.Set(); return; }

            var app = new Application();
            var main = new Launcher().window;
            var listener = ThreadPool.RegisterWaitForSingleObject(activate, (state, timedOut) =>
                main.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
                    foreach (Window dialog in main.OwnedWindows)
                    {
                        if (dialog.IsVisible) { dialog.Activate(); return; }
                    }
                    main.Activate();
                })), null, Timeout.Infinite, false);
            try { app.Run(main); }
            finally { listener.Unregister(null); }
        }
    }

    static Launcher() { EffectFiles.Register(); }

    private Launcher() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Vencord"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VencordLauncher", "preferences.txt"), null)
    {
        StartUpdateChecks();
    }

    private Launcher(string workspace, string preferences, string discordRoot)
    {
        repo = workspace;
        preferencesFile = preferences;
        this.discordRoot = discordRoot;
        profile = discordRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        profileTitle = Path.GetFileName(profile);
        LoadPreferences();
        using (var layout = Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.xaml"))
            window = (Window)XamlReader.Load(layout);

        using (var icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.png"))
        {
            var bitmap = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            window.Icon = bitmap;
            var mark = View<Border>("AppMark");
            RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
            mark.Background = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
        }

        log = View<RichTextBox>("Log");
        ResetLog();
        input = View<TextBox>("Input");
        targets = View<ListBox>("Targets");
        languages = View<ListBox>("Languages");
        foreach (ListBoxItem item in languages.Items)
            if ((string)item.Tag == language)
                languages.SelectedItem = item;

        View<Button>("Home").Click += (s, e) => Navigate("Home");
        View<Button>("Plugins").Click += (s, e) => Navigate("Plugins");
        InitializePluginImport();
        View<ListBox>("CategoryFilter").SelectionChanged += (s,e) =>
        {
            int selected = View<ListBox>("CategoryFilter").SelectedIndex;
            for (int i=1; i<=3; i++)
                View<StackPanel>("SettingsGroup"+i).Visibility = selected == i - 1 ? Visibility.Visible : Visibility.Collapsed;
            View<ScrollViewer>("SettingsScroll").ScrollToTop();
        };
        View<Button>("Settings").Click += (s, e) => Navigate("Settings");
        View<Button>("Minimize").Click += (s, e) => SystemCommands.MinimizeWindow(window);
        View<Button>("Close").Click += (s, e) => window.Close();
        View<CheckBox>("AutoStash").IsChecked = autoStash;
        View<CheckBox>("ClearBefore").IsChecked = clearBefore;
        View<CheckBox>("AutoStash").Click += (s, e) => ChangeAutoStash();
        View<CheckBox>("ClearBefore").Click += (s, e) =>
        {
            clearBefore = View<CheckBox>("ClearBefore").IsChecked == true;
            SavePreferences();
        };
        var warnBeforeClose = View<CheckBox>("WarnBeforeClosingDiscord");
        warnBeforeClose.IsChecked = warnBeforeClosingDiscord;
        warnBeforeClose.Click += (s, e) =>
        {
            warnBeforeClosingDiscord = warnBeforeClose.IsChecked == true;
            SavePreferences();
        };
        View<Button>("Browse").Click += (s, e) => BrowseRepo();
        View<Button>("Refresh").Click += (s, e) =>
        {
            SpinRefresh();
            RefreshWorkspace();
        };
        View<Button>("Apply").Click += async (s, e) => await ApplyPlugins();
        View<Button>("Install").Click += async (s, e) => await InWorkflow(InstallDependencies);
        View<Button>("SelfUpdate").Click += async (s, e) => await InWorkflow(() => RunTool("UpdatingPnpm", "pnpm", "self-update"));
        View<Button>("Pull").Click += async (s, e) => await UpdateRepo();
        View<Button>("GitStatus").Click += async (s, e) => await InWorkflow(() => RunTool("Running", "git", "status"));
        View<Button>("QuickBuild").Click += async (s, e) => await InWorkflow(BuildVencord);
        View<Button>("Uninject").Click += async (s, e) => await Uninject();
        View<Button>("Copy").Click += (s, e) => CopyText(LogText(), "Copy");
        View<Button>("CopyPath").Click += (s, e) => CopyText(repo, "CopyPath");
        View<Button>("Clear").Click += (s, e) => ResetLog();
        View<Button>("Send").Click += async (s, e) => await SendInput();
        input.KeyDown += async (s, e) =>
        {
            if (!busy && (e.Key == Key.Up || e.Key == Key.Down))
            {
                MoveHistory(e.Key == Key.Up ? -1 : 1);
                e.Handled = true;
                return;
            }
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await SendInput();
        };
        View<Button>("DashboardToggle").Click += (s,e) =>
        {
            var panel = View<Border>("Dashboard");
            panel.Visibility = panel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            UpdateDashboard();
        };
        View<Button>("DashboardOpen").Click += async (s,e) =>
        {
            Edition client;
            if (!busy && editions.TryGetValue(selectedEdition, out client)) await RunDiscordStep(true, client);
        };
        window.Activated += (s,e) =>
        {
            if (busy || openDialogs != 0 || !hasRenderedTargets || renderingTargets) return;
            FindTargets();
            RenderTargets();
        };
        targets.SelectionChanged += (s, e) =>
        {
            if (renderingTargets) return;
            if (targets.SelectedItem is ListBoxItem) selectedEdition = ((ListBoxItem)targets.SelectedItem).Uid;
            UpdateControls();
        };
        languages.SelectionChanged += (s, e) =>
        {
            var selected = (ListBoxItem)languages.SelectedItem;
            if (selected == null) return;
            language = (string)selected.Tag;
            Translate();
            RefreshWorkspaceLabels();
            if (currentPage == "Plugins") RenderPlugins();
            SavePreferences();
        };
        window.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (UpdatePageOpen) LeaveUpdatePage();
            else Navigate("Home");
        };
        window.Closing += (s, e) =>
        {
            if (!busy) return;
            e.Cancel = true;
            if (closeAfterTask) return;
            string choice = Ask(T(importingPlugins ? "PluginImportClose" : installerWriting ? "CloseWait" : "CloseRunning"),
                "WaitThenClose", installerWriting ? null : "StopThenClose", "GoBack");
            if (choice == "GoBack") return;
            if (!busy) { QueueClose(); return; }
            closeAfterTask = true;
            if (choice == "StopThenClose") CancelOperation();
        };

        InitializeUiverseControls();
        InitializeAccentPicker();
        InitializeConsoleBackground();
        InitializeActionIcons();
        InitializeOperations();
        InitializeAppUpdates();
        PaintTheme();
        Translate();
        RefreshWorkspace();
        Navigate("Home");
        ObserveControls(View<Grid>("Root"));
        InitializeMotionPreference();
        UpdateControls();
    }

    private TView View<TView>(string name) where TView : FrameworkElement
    {
        return (TView)window.FindName(name);
    }

    private string T(string key)
    {
        return Words.Get(language, key);
    }

    private void Translate()
    {
        window.FlowDirection = language == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        window.Language = XmlLanguage.GetLanguage(language == "ar" ? "ar-MA" : language);
        foreach (string name in new[] { "TargetTitle", "Maintenance", "InstallText", "SelfText", "PullText",
            "PreferencesTitle", "LanguageTitle", "ConsoleTitle", "ConsoleHint", "PluginTitle",
            "PluginHint", "FolderTitle", "StashTitle", "StashInfo", "ClearTitle", "ClearInfo", "DiscordCloseTitle", "DiscordCloseInfo", "AccentTitle" })
            View<TextBlock>(name).Text = T(name);

        foreach (string name in new[] { "Home", "Plugins", "Settings", "Refresh", "CopyPath", "Minimize", "Close", "Clear", "Copy", "Browse", "Apply" })
        {
            var button = View<Button>(name);
            button.ToolTip = T(name);
            AutomationProperties.SetName(button, T(name));
        }
        AutomationProperties.SetName(targets, T("TargetTitle"));
        View<Button>("CopyPath").Content = T("CopyPath");
        AutomationProperties.SetName(languages, T("LanguageTitle"));
        AutomationProperties.SetName(log, T("ConsoleTitle"));
        View<TextBlock>("ImportPluginLabel").Text = T("ImportPlugin");
        AutomationProperties.SetName(View<Button>("ImportPlugin"), T("ImportPlugin"));
        AutomationProperties.SetName(View<CheckBox>("AutoStash"), T("StashTitle"));
        AutomationProperties.SetName(View<CheckBox>("ClearBefore"), T("ClearTitle"));
        AutomationProperties.SetName(View<CheckBox>("WarnBeforeClosingDiscord"), T("DiscordCloseTitle"));
        AutomationProperties.SetHelpText(View<CheckBox>("WarnBeforeClosingDiscord"), T("DiscordCloseInfo"));
        TranslateAccentPicker();
        for (int i=1; i<=3; i++)
        {
            string label = T("SettingsCategory"+i);
            ((ListBoxItem)View<ListBox>("CategoryFilter").Items[i - 1]).Content = label;
        }
        TranslateConsoleBackground();
        TranslateOperations();
        TranslateAppUpdates();
        UpdateControls();
        UpdateStatus();
    }

    private async Task InWorkflow(Func<Task> run, bool requiresRepo = true)
    {
        if (busy) return;
        FileStream exclusive = AcquireOperationLock();
        if (exclusive == null) return;
        using (exclusive) await ExecuteWorkflow(run, requiresRepo);
    }

    // Shared by every task that writes to the Vencord folder, across Manager windows.
    private FileStream AcquireOperationLock()
    {
        try
        {
            string settings = Path.GetDirectoryName(preferencesFile);
            Directory.CreateDirectory(settings);
            return new FileStream(Path.Combine(settings, "operation.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }
        catch (IOException error)
        {
            int code = error.HResult & 0xffff;
            ReportNotice(code == 32 || code == 33 ? "OperationBusy" : "PreferencesError");
            return null;
        }
        catch (UnauthorizedAccessException) { ReportNotice("PreferencesError"); return null; }
    }

    private async Task ExecuteWorkflow(Func<Task> run, bool requiresRepo)
    {
        busy = true;
        Exception failure = null;
        string failedStage = null;
        lastCommand = null;
        operation = new CancellationTokenSource();
        if (clearBefore) ResetLog();
        noticeKey = noticeDetail = null;
        UpdateNotice();
        Navigate("Home");
        SetStatus("Running");
        UpdateControls();
        try
        {
            if (requiresRepo && !Directory.Exists(repo))
                throw new InvalidOperationException(T("MissingRepo"));
            if (requiresRepo && repo.StartsWith(@"\\"))
                throw new InvalidOperationException(T("LocalDrive"));
            await run();
            operation.Token.ThrowIfCancellationRequested();
            if (statusKey != "Canceled" && statusKey != "DoneWarning" && statusKey != "Applied") SetStatus("Done");
        }
        catch (OperationCanceledException)
        {
            SetStatus("Canceled");
            if (setupStep != 0) ReportNotice("SetupCanceled");
            else AddLine(T("Canceled"));
        }
        catch (Exception error)
        {
            string stage = StatusLabel();
            failure = error;
            failedStage = stage;
            string next = T(statusKey == "Building" ? "BuildRetry" : statusKey == "Installing" ? "InstallRetry" : "ActionRetry");
            SetStatus("Failed");
            if (setupStep != 0) ReportNotice("SetupFailed", SetupProgressLabel() + " · " + error.Message);
            else ReportNotice("StageFailed", stage + " · " + next);
            AddLine(error.Message);
        }
        finally
        {
            activeProcess = null;
            operation.Dispose();
            operation = null;
            busy = false;
            setupStep = 0;
            // ChangePatch actualise déjà la cible exacte, y compris lors de la récupération.
            UpdateStatus();
            UpdateControls();
            if (closeAfterTask) QueueClose();
            else QueueUpdatePage();
        }
        // The update page explains its own errors.
        if (failure != null && !closeAfterTask && !installingUpdate) QueueErrorHelp(failure, failedStage, run, requiresRepo);
    }

    private void QueueClose()
    {
        window.Dispatcher.BeginInvoke(new Action(window.Close));
    }

    private async Task SendInput()
    {
        string value = input.Text;
        if (!busy)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            if (history.Count == 0 || history[history.Count - 1] != value) history.Add(value);
            if (history.Count > 100) history.RemoveAt(0);
            historyIndex = history.Count;
            commandDraft = "";
            input.Clear();
            var action = ManualInstaller.Match(value);
            if (action.Success)
            {
                if (action.Groups[1].Value.Equals("uninject", StringComparison.OrdinalIgnoreCase)) await Uninject();
                else await ApplyEdition(false);
                return;
            }
            await InWorkflow(() => RunRaw(value));
            return;
        }

        if (await SendToProcess(value, false))
        {
            if (input.Text == value) input.Clear();
        }
        else
            ReportNotice("NoInput");
    }

    private void UpdateControls()
    {
        View<Button>("ImportPlugin").IsEnabled = !busy && !readingPlugins;
        bool hasTarget = SelectedTarget() != null;
        View<Button>("Apply").IsEnabled = !busy && hasTarget && repoValid;
        View<Button>("Uninject").IsEnabled = !busy && hasTarget && repoValid;
        foreach (string name in new[] { "SelfUpdate", "Refresh", "Browse", "GitStatus" })
            View<Button>(name).IsEnabled = !busy;
        foreach (string name in new[] { "Install", "QuickBuild" })
            View<Button>(name).IsEnabled = !busy && repoValid;
        View<Button>("GitStatus").IsEnabled = !busy && repoGit;
        View<Button>("Pull").IsEnabled = !busy && repoValid && repoGit;
        View<CheckBox>("AutoStash").IsEnabled = !busy;
        View<CheckBox>("WarnBeforeClosingDiscord").IsEnabled = !busy;
        var target = targets.SelectedItem as ListBoxItem;
        View<TextBlock>("TargetFooter").Text = T("TargetPrefix") + (target != null ? " " + target.Uid : " —");
        var apply = View<Button>("Apply");
        string applyLabel = hasTarget ? String.Format(T("ApplyTo"), target.Uid) : T("Apply");
        View<TextBlock>("ApplyLabel").Text = applyLabel;
        apply.ToolTip = applyLabel;
        AutomationProperties.SetName(apply, applyLabel);
        UpdateDashboard();
        targets.IsEnabled = !busy;
        var send = View<Button>("Send");
        string action = T(busy ? "Send" : "Run");
        send.ToolTip = action;
        AutomationProperties.SetName(send, action);
        View<TextBlock>("InputLabel").Text = T(busy ? "Reply" : "Command");
        AutomationProperties.SetName(input, View<TextBlock>("InputLabel").Text);
        UpdateOperationControls(hasTarget);
        View<Button>("ReleaseCheck").IsEnabled = !busy && !checkingRelease;
        View<Button>("ReleaseAvailable").IsEnabled = !busy;
    }

    private void SetStatus(string key, string edition = null)
    {
        statusKey = key;
        statusEdition = edition;
        UpdateStatus();
    }

    private string StatusLabel()
    {
        return statusEdition == null ? T(statusKey) : String.Format(T(statusKey), statusEdition);
    }

    private void UpdateDashboard()
    {
        var toggle = View<Button>("DashboardToggle");
        string hint = T(View<Border>("Dashboard").Visibility == Visibility.Visible ? "DashboardFocus" : "DashboardShow");
        toggle.ToolTip = hint;
        AutomationProperties.SetName(toggle, hint);
        var open = View<Button>("DashboardOpen");
        Edition client;
        bool found = editions.TryGetValue(selectedEdition ?? "", out client) && !client.AccessDenied;
        string state = !found ? "NotDetected" : client.Name == "Phoenix" ? "PhoenixLaunchOnly" :
            client.StateKey(System.IO.Path.Combine(repo, "dist", "patcher.js"));
        string version = found ? System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(client.Executable)) : "";
        if (version.StartsWith("app-")) version = version.Substring(4);
        else if (version.StartsWith("phoenix-")) version = version.Substring(8);
        else version = "";
        View<TextBlock>("DashboardClient").Text = found ? "Discord " + client.Name + "  ·  " + T(state) : T("ChooseEdition");
        var detail = View<TextBlock>("ConsoleGuidance");
        detail.Text = busy ? StatusLabel() : found ? version : "";
        if (busy && found && version.Length > 0) detail.Text = version + "   /   " + detail.Text;
        detail.Visibility = detail.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        open.Content = T("OpenEdition");
        open.Visibility = found && state != "PatchIncomplete" ? Visibility.Visible : Visibility.Collapsed;
        open.IsEnabled = !busy;
    }

    private void UpdateStatus()
    {
        var status = View<TextBlock>("Status");
        status.Text = StatusLabel();
        UpdateDashboard();
        status.ToolTip = status.Text;
        string role = statusKey == "Failed" ? "Error" : statusKey == "Ready" ? "Muted" : (statusKey == "Done" || statusKey == "Applied") ? "Good" : statusKey == "DoneWarning" ? "Warning" : "Focus";
        status.SetResourceReference(TextBlock.ForegroundProperty, role);
        View<System.Windows.Shapes.Ellipse>("StatusDot").SetResourceReference(System.Windows.Shapes.Shape.FillProperty, role);
        SetStatusPulse(busy && window.WindowState != WindowState.Minimized && currentPage == "Home"
            && statusKey != "Failed" && statusKey != "Done" && statusKey != "Applied" && statusKey != "Canceled" && statusKey != "DoneWarning");
    }

    private void LoadPreferences()
    {
        try
        {
            if (!File.Exists(preferencesFile)) return;
            var values = File.ReadAllLines(preferencesFile);
            if (values.Length > 1 && Words.IsLanguage(values[1])) language = values[1];
            if (values.Length > 2 && !String.IsNullOrWhiteSpace(values[2]))
            {
                string path = FullLocalPath(values[2]);
                if (path != null) repo = path;
                else preferenceNotice = true;
            }
            if (values.Length > 3) autoStash = values[3] != "0";
            if (values.Length > 4) clearBefore = values[4] == "1";
            if (values.Length > 5) LoadAccent(values[5]);
            if (values.Length > 6 && values[6] == "850") legacyCodePage = 850;
            firstSetupCompleted = values.Length > 7 && values[7] == "1";
            if (values.Length > 8) warnBeforeClosingDiscord = values[8] != "0";
            LoadConsoleBackground(values);
            if (values.Length > 14)
            {
                titleCustom = values[11] == "1";
                titleValue = values[12];
                int n;
                if (int.TryParse(values[13],out n)) titleStyle = Math.Max(0,Math.Min(5,n));
                if (int.TryParse(values[14],out n)) titleSize = Math.Max(14,Math.Min(36,n));
            }
            Color titleColor;
            if (values.Length > 10 && TryAccentHex(values[10], out titleColor)) wordmarkColor = titleColor;
            if (values.Length > 15)
            {
                var locations = values[15].Split('|');
                for (int i = 0; i < Math.Min(locations.Length, discordLocations.Length); i++)
                    discordLocations[i] = FullLocalPath(locations[i]);
            }
        }
        catch (IOException) { preferenceNotice = true; }
        catch (UnauthorizedAccessException) { preferenceNotice = true; }
    }

    private void SavePreferences()
    {
        try
        {
            WritePreferences();
        }
        catch (IOException) { ReportNotice("PreferencesError"); }
        catch (UnauthorizedAccessException) { ReportNotice("PreferencesError"); }
    }

    private void WritePreferences()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(preferencesFile));
        WriteAtomic(preferencesFile, new[] { "dark", language, repo, autoStash ? "1" : "0",
            clearBefore ? "1" : "0", useSilverAccent ? "silver" : AccentHex(customAccent), legacyCodePage.ToString(), firstSetupCompleted ? "1" : "0", warnBeforeClosingDiscord ? "1" : "0",
            ConsoleBackgroundPreferences(), wordmarkColor.HasValue ? AccentHex(wordmarkColor.Value) : "", titleCustom ? "1":"0", titleValue, titleStyle.ToString(), titleSize.ToString(),
            String.Join("|", discordLocations) });
    }
}
