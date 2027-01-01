using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class SmokeTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
    private readonly object launcher;
    private readonly Type launcherType;
    private readonly Window window;
    private readonly string root;
    private readonly string stub;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var type = Assembly.Load(File.ReadAllBytes(args[0])).GetType("Launcher", true);
            if (args.Length > 3 && args[3] == "--audit-only")
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var audit = new SmokeTests(type, args[1], args[2]);
                audit.RunDiscordCases(audit.TestAuditCases);
                return 0;
            }
            if (args.Length > 3 && (args[3] == "--patch-only" || args[3] == "--discord-only"))
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var discord = new SmokeTests(type, args[1], args[2]);
                if (args[3] == "--discord-only") discord.RunDiscordCases(discord.TestDiscordDetectionAndLaunch);
                else discord.RunDiscordCases(discord.TestPatchRecoveryCases);
                return 0;
            }
            if (args.Length > 3 && args[3] == "--update-only")
            {
                UpdateCleanupTests.Run(type, args[1]);
                return 0;
            }
            InstallerTrustTests.Run(type, args[1], args[2]);
            if (args.Length > 3 && args[3] == "--installer-only") return 0;
            UpdateCleanupTests.Run(type, args[1]);
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var tests = new SmokeTests(type, args[1], args[2]);
            tests.Run();
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private SmokeTests(Type type, string root, string stub)
    {
        this.root = root;
        this.stub = stub;
        launcherType = type;
        string preferences = Path.Combine(root, "s", "prefs.txt");
        type.Assembly.GetType("EffectFiles").GetField("DataDirectory", Members).SetValue(null, Path.Combine(root, "effects-data"));
        string repo = Path.Combine(root, "repo");
        Directory.CreateDirectory(Path.Combine(repo, "dist"));
        File.WriteAllText(Path.Combine(repo, "dist", "patcher.js"), "test fixture");
        launcher = Activator.CreateInstance(type, Members, null, new object[] { repo, preferences, root }, null);
        window = (Window)type.GetField("window", Members).GetValue(launcher);
        Set("firstSetupCompleted", true);
        Set("repoValid", true);
        Set("installerDigest", InstallerTrustTests.Digest(stub));

        string cache = Path.Combine(Path.GetDirectoryName(preferences), "installer");
        Directory.CreateDirectory(cache);
        File.Copy(stub, Path.Combine(cache, "VencordInstallerCli.exe"));
    }

    private void Run()
    {
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.Show();

        try
        {
            Pump(350);
            Require(window.IsLoaded && window.ActualWidth > 0 && window.Title == "Vencord Manager",
                "La fenêtre WPF s’ouvre.");
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(window.Dispatcher));
            TestSceneSettings();
            TestWindowSize();
            TestPaintedControls();
            TestKeyboardStops();
            TestTextFits();
            TestDialogTextFits();
            TestEveryMessage();
            TestNoticeColors();
            TestTitleColor();
            TestDroppedPlugin();
            TestPluginSources();
            TestProtectedFolder();
            TestPluginSearch();
            TestFailedUpdateKeepsChanges();
            TestSidebar();
            TestRecovery();
            TestErrorHelp();
            TestUpdatePage();
            var list = (ListBox)window.FindName("Targets");
            var row = (ListBoxItem)list.Items[0];
            window.UpdateLayout();
            row.ApplyTemplate();
            Require(row.Template.FindName("ChipWash", row) != null, "Animation de la ligne Discord disponible.");
            Call("PaintCallChip", row.Uid, false);
            Call("PaintCallChip", row.Uid, true);
            TestTargetedRestart();
            TestCanceledConfirmation();
            TestFalseInstallerSuccess();
            TestPatchRecoveryCases();
            TestDiscordDetectionAndLaunch();
        }
        finally { window.Close(); }
    }

    private void TestSceneSettings()
    {
        Call("Navigate", "Settings");
        var categories = (ListBox)window.FindName("CategoryFilter");
        Require(categories.Items.Count == 3 && categories.SelectedIndex == 0, "Trois catégories, Général sélectionné.");
        categories.SelectedIndex = 1;
        var choice = (ComboBox)window.FindName("SceneChoice");
        var brightness = (Slider)window.FindName("SceneBrightness");
        var frame = (Border)window.FindName("SceneFrame");
        int original = choice.SelectedIndex;
        choice.SelectedIndex = 4;
        brightness.Value = 120;
        choice.SelectedIndex = 2;
        choice.SelectedIndex = 4;
        Require(brightness.Value == 120 && ((TextBlock)window.FindName("ScenePercent")).Text == "120%",
            "La luminosité est conservée pour chaque motif.");
        ((Button)window.FindName("SceneReset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(brightness.Value == 100, "La réinitialisation restaure la luminosité.");
        window.Width = 1300;
        window.UpdateLayout();
        Require(Grid.GetColumn(frame) == 1, "L’aperçu est à droite sur une fenêtre large.");
        window.Width = 650;
        window.UpdateLayout();
        Require(Grid.GetRow(frame) == 1 && frame.ActualWidth > 150, "L’aperçu passe dessous sur une petite fenêtre.");
        choice.SelectedIndex = original;
        window.Width = 1120;
        Call("Navigate", "Home");
    }

    private void TestWindowSize()
    {
        double width = window.Width, height = window.Height;
        window.Width = 900;
        window.Height = 600;
        foreach (string page in new[] { "Plugins", "Settings", "Home" }) { Call("Navigate", page); Pump(700); }
        // What an effect raises when it is created.
        var host = (UIElement)window.FindName("WordmarkHost");
        host.RaiseEvent((RoutedEventArgs)Activator.CreateInstance(typeof(DpiChangedEventArgs),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
            new object[] { new DpiScale(1, 1), new DpiScale(1.5, 1.5), Window.DpiChangedEvent, host }, null));
        Pump(300);
        Require(Math.Abs(window.ActualWidth - 900) < 2 && Math.Abs(window.ActualHeight - 600) < 2, "La fenêtre garde la taille choisie en changeant de page.");
        window.Width = width;
        window.Height = height;
        Pump(200);

        // What Windows looks at before letting the mouse or a shortcut resize a window.
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        int style = GetWindowLong(handle, -16);
        Require((style & 0x00040000) == 0 && (style & 0x00010000) == 0 && (style & 0x00020000) != 0,
            "La fenêtre se réduit, mais ne se redimensionne pas et ne s’agrandit pas.");
        GetWindowRect(handle, out bounds);
        var edges = new[] { new[] { bounds.Left + 1, (bounds.Top + bounds.Bottom) / 2 }, new[] { bounds.Right - 2, (bounds.Top + bounds.Bottom) / 2 },
            new[] { (bounds.Left + bounds.Right) / 2, bounds.Top + 1 }, new[] { (bounds.Left + bounds.Right) / 2, bounds.Bottom - 2 }, new[] { bounds.Right - 2, bounds.Bottom - 2 } };
        foreach (var edge in edges)
        {
            int hit = SendMessage(handle, 0x0084, IntPtr.Zero, new IntPtr((edge[1] << 16) | (edge[0] & 0xFFFF))).ToInt32();
            Require(hit < 10 || hit > 17, "Aucun bord ne sert à redimensionner la fenêtre (" + hit + ").");
        }
        SendMessage(handle, 0x00A3, new IntPtr(2), new IntPtr(((bounds.Top + 15) << 16) | (((bounds.Left + bounds.Right) / 2) & 0xFFFF)));
        Pump(300);
        Require(window.WindowState == WindowState.Normal && Math.Abs(window.ActualWidth - width) < 2 && Math.Abs(window.ActualHeight - height) < 2,
            "Un double-clic sur la barre du haut ne change pas la taille.");
    }

    private Bounds bounds;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr handle, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out Bounds bounds);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wide, IntPtr extra);

    private void TestPaintedControls()
    {
        Call("Navigate", "Settings");
        var tabs = (ListBox)window.FindName("CategoryFilter");
        foreach (int tab in new[] { 1, 2 })
        {
            tabs.SelectedIndex = tab;
            Pump(300);
            foreach (string name in tab == 1 ? new[] { "TitleColorButton", "TitleColorReset" } : new[] { "SetupAll", "CheckTools", "LegacyEncoding" })
            {
                var control = (Control)window.FindName(name);
                var face = (Border)control.Template.FindName(name == "LegacyEncoding" ? "Track" : "Face", control);
                var color = ((System.Windows.Media.SolidColorBrush)face.Background).Color;
                Require(color.A == 255 && color != ((System.Windows.Media.SolidColorBrush)window.Resources["Control"]).Color,
                    "Visible sur sa carte sans passer la souris : " + name);
            }
        }
        tabs.SelectedIndex = 0;
        Call("Navigate", "Home");
    }

    private void TestKeyboardStops()
    {
        Call("Navigate", "Settings");
        ((ListBox)window.FindName("CategoryFilter")).SelectedIndex = 1;
        Pump(300);
        foreach (string name in new[] { "WordmarkHost", "ApplyIcon", "CommandIcon", "ImportPluginIcon", "PluginList" })
            Require(!((UIElement)window.FindName(name)).Focusable, "La touche Tab ignore l'élément décoratif : " + name);
        foreach (string name in new[] { "AccentSlider", "TitleSize", "SceneBrightness" })
        {
            var slider = (Slider)window.FindName(name);
            var track = (System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track", slider);
            Require(track == null || (!track.DecreaseRepeatButton.Focusable && !track.IncreaseRepeatButton.Focusable),
                "Un curseur compte pour un seul arrêt de la touche Tab : " + name);
        }
        foreach (string name in new[] { "Install", "SelfUpdate", "Pull", "TitleMode", "TitleStyle", "TitleSize" })
            Require(System.Windows.Automation.AutomationProperties.GetName((DependencyObject)window.FindName(name)).Length > 0,
                "Nom lisible par un lecteur d'écran : " + name);
        ((ListBox)window.FindName("CategoryFilter")).SelectedIndex = 0;
        Call("Navigate", "Home");
    }

    private void TestTextFits()
    {
        double width = window.Width, height = window.Height;
        var side = (ScrollViewer)((Border)window.FindName("ConsoleSidebar")).Child;
        var tabs = (ListBox)window.FindName("CategoryFilter");
        var content = (FrameworkElement)window.FindName("Root");
        var problems = new System.Collections.Generic.List<string>();
        var sizes = new[] { new Size(650, 450), new Size(1120, 735), new Size(1500, 900) };
        foreach (var expander in Descendants(window).OfType<Expander>().ToArray()) expander.IsExpanded = true;
        int screens = 0;
        foreach (var size in sizes)
        {
            window.Width = size.Width;
            window.Height = size.Height;
            foreach (string language in new[] { "fr", "en", "tr", "ar" })
            {
                Set("language", language);
                Call("Translate");
                Call("RefreshWorkspaceLabels");
                foreach (string page in new[] { "Home", "Plugins", "Settings0", "Settings1", "Settings2", "Update" })
                {
                    if (page == "Update")
                    {
                        Set("availableUpdate", Call("ReadRelease", "{\"tag_name\":\"v9.0.0\",\"body\":\"## Notes\\r\\n- Note\",\"assets\":[{\"name\":\"VencordManager.exe\",\"size\":2587136,\"digest\":\"sha256:" + new string('a', 64) + "\",\"browser_download_url\":\"https://github.com/smehk/vencord-manager-downloads/releases/download/v9.0.0/VencordManager.exe\"}]}"));
                        Call("ShowUpdatePage");
                    }
                    else Call("Navigate", page.StartsWith("Settings") ? "Settings" : page);
                    if (page.StartsWith("Settings")) tabs.SelectedIndex = page[8] - '0';
                    Pump(page == "Home" || page == "Update" ? 500 : 200);
                    foreach (var expander in Descendants(window).OfType<Expander>().ToArray()) expander.IsExpanded = true;
                    foreach (string problem in TextFit.Problems(content))
                        problems.Add(size.Width + " " + language + " " + page + " " + problem);
                    screens++;
                    if (page != "Update") continue;
                    Call("LeaveUpdatePage");
                    Set("availableUpdate", null);
                    Call("TranslateAppUpdates");
                    Pump(300);
                }
            }
        }
        foreach (var expander in Descendants(window).OfType<Expander>().ToArray()) expander.IsExpanded = false;
        Set("language", "fr");
        Call("Translate");
        Call("RefreshWorkspaceLabels");
        tabs.SelectedIndex = 0;
        Call("Navigate", "Home");
        window.Width = width;
        window.Height = height;
        Pump(200);
        Require(problems.Count == 0, "Aucun texte coupé sur " + screens + " écrans (3 tailles, 4 langues)."
            + (problems.Count == 0 ? "" : Environment.NewLine + String.Join(Environment.NewLine, problems)));
    }

    private void TestDialogTextFits()
    {
        double width = window.Width;
        var problems = new System.Collections.Generic.List<string>();
        var questions = new[] {
            new[] { "MisplacedInfo", "MisplacedRemove", "MisplacedTry", "GoBack" }, new[] { "PluginBrokenInfo", "PluginSetAside", null, "GoBack" },
            new[] { "DiscordQuestion", "Proceed", null, "GoBack" }, new[] { "FolderWrongInfo", null, null, "PluginIssueClose" } };
        int shown = 0;
        window.Width = 650;
        foreach (string language in new[] { "fr", "en", "tr", "ar" })
        {
            Set("language", language);
            foreach (var question in questions)
            {
                var close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                close.Tick += (s, e) =>
                {
                    var dialog = OpenDialog();
                    if (dialog == null) return;
                    close.Stop();
                    foreach (string problem in TextFit.Problems((FrameworkElement)dialog.Content)) problems.Add(language + " " + question[0] + " " + problem);
                    shown++;
                    dialog.Close();
                };
                close.Start();
                Call("Ask", ((string)Call("T", question[0])).Replace("{0}", "Canary"), question[1], question[2], question[3]);
            }
        }
        Set("language", "fr");
        window.Width = width;
        Pump(200);
        Require(shown == 16 && problems.Count == 0, "Aucun texte coupé dans les fenêtres de question (4 langues)."
            + (problems.Count == 0 ? "" : Environment.NewLine + String.Join(Environment.NewLine, problems)));
    }

    // Every error message and every import window, in every language.
    private void TestEveryMessage()
    {
        var problems = new System.Collections.Generic.List<string>();
        var counts = new[] { 0, 0 };
        string label = "";
        Action<int, Action> show = (kind, open) =>
        {
            var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            look.Tick += (s, e) =>
            {
                var dialog = OpenDialog();
                if (dialog == null || !dialog.IsLoaded) return;
                look.Stop();
                foreach (string problem in TextFit.Problems((FrameworkElement)dialog.Content)) problems.Add(label + " " + problem);
                // 1920 x 1080 at 150 %: the smallest common space, taskbar removed.
                if (dialog.ActualHeight > 688) problems.Add(label + " fenêtre trop haute : " + dialog.ActualHeight);
                counts[kind]++;
                dialog.Close();
            };
            look.Start();
            open();
        };

        var rules = ((Array)launcherType.GetField("ErrorRules", Members).GetValue(null)).Cast<object>().ToArray();
        var texts = rules.Select(rule => (string)rule.GetType().GetField("Text").GetValue(rule)).Concat(new[] { "Unknown", "Command", "FolderProtected" }).Distinct().ToArray();
        var explanation = launcherType.GetNestedType("ErrorExplanation", Members);
        var selectionType = launcherType.GetNestedType("PluginSelection", Members);
        var candidate = launcherType.GetNestedType("PluginCandidate", Members);
        var reasons = new[] { "Archive", "BetterDiscord", "Exists", "Loose", "Missing", "None", "TooBig", "Unreadable", "Vencord" };
        Func<int, int, object> selection = (plugins, issues) =>
        {
            object made = Activator.CreateInstance(selectionType);
            selectionType.GetField("Root").SetValue(made, @"C:\Users\Quelqu'un\Documents\Mes projets\Vencord\src\userplugins");
            for (int i = 0; i < plugins; i++)
            {
                object plugin = Activator.CreateInstance(candidate);
                candidate.GetField("Name").SetValue(plugin, "NotifyUserChanges" + i);
                ((System.Collections.IList)selectionType.GetField("Plugins").GetValue(made)).Add(plugin);
            }
            for (int i = 0; i < issues; i++)
                selectionType.GetMethod("Reject").Invoke(made, new object[] { "Mon dossier de plugins (" + i + ").zip", "PluginIssue" + reasons[i % reasons.Length], "./composants/Fenetre" });
            return made;
        };

        foreach (string language in new[] { "fr", "en", "tr", "ar" })
        {
            Set("language", language);
            Call("Translate");
            foreach (string text in texts)
            {
                label = language + " Help" + text;
                string message = (string)Call("T", "Help" + text);
                var parts = message.Split('\n');
                if (parts.Length != 2 || parts.Any(String.IsNullOrWhiteSpace)) { problems.Add(label + " : explication ou solution absente"); continue; }
                Set("language", "fr");
                if (language != "fr" && message == (string)Call("T", "Help" + text)) problems.Add(label + " : pas traduit");
                Set("language", language);
                object help = Activator.CreateInstance(explanation);
                foreach (var field in new[] { new[] { "Code", "VCM-TEST-00" }, new[] { "Meaning", parts[0] }, new[] { "Solution", parts[1] }, new[] { "Detail", "" } })
                    explanation.GetField(field[0]).SetValue(help, field[1]);
                explanation.GetField("Retry").SetValue(help, true);
                show(0, () => Call("ShowErrorHelp", help, (string)Call("ErrorReport", new Exception(new string('x', 400)), help, "Test")));
            }
            for (int i = 0; i < reasons.Length; i++)
            {
                label = language + " refus " + reasons[i];
                object refused = Activator.CreateInstance(selectionType);
                selectionType.GetMethod("Reject").Invoke(refused, new object[] { "Mon dossier de plugins.zip", "PluginIssue" + reasons[i], "./composants/Fenetre" });
                show(1, () => Call("ShowImportIssues", refused));
            }
            foreach (var mix in new[] { new[] { 1, 0 }, new[] { 12, 0 }, new[] { 1, 9 }, new[] { 12, 9 } })
            {
                label = language + " import " + mix[0] + "+" + mix[1];
                object chosen = selection(mix[0], mix[1]);
                show(1, () => Call("ConfirmImport", chosen));
            }
            label = language + " refus multiples";
            show(1, () => Call("ShowImportIssues", selection(0, 9)));
        }
        Set("language", "fr");
        Call("Translate");
        Require(counts[0] == texts.Length * 4 && counts[1] == 14 * 4 && problems.Count == 0,
            "Messages d'erreur (" + counts[0] + ") et fenêtres d'import (" + counts[1] + ") entiers et traduits dans les 4 langues."
            + (problems.Count == 0 ? "" : Environment.NewLine + String.Join(Environment.NewLine, problems)));
    }

    private void TestNoticeColors()
    {
        var notice = (TextBox)window.FindName("ConsoleNotice");
        Func<string, string, bool> has = (key, role) =>
        {
            Set("noticeKey", key);
            Call("UpdateNotice");
            return ((System.Windows.Media.SolidColorBrush)notice.Foreground).Color == ((System.Windows.Media.SolidColorBrush)window.Resources[role]).Color
                && (string)Call("T", key) != key;
        };
        Require(((string[])launcherType.GetField("GoodNotices", Members).GetValue(null)).All(key => has(key, "Good")), "Les réussites s'affichent en vert.");
        Require(new[] { "StageFailed", "MissingRepo", "RestartFailed", "PluginImportFailed" }.All(key => has(key, "Warning")), "Les problèmes restent en orange.");
        Set("noticeKey", null);
        Call("UpdateNotice");
    }

    private void TestTitleColor()
    {
        Call("Navigate", "Settings");
        ((ListBox)window.FindName("CategoryFilter")).SelectedIndex = 1;
        Pump(200);
        var open = (Button)window.FindName("TitleColorButton");
        var hex = (TextBlock)window.FindName("TitleColorHex");
        var reset = (Button)window.FindName("TitleColorReset");
        var swatch = ((WrapPanel)window.FindName("TitleSwatches")).Children.OfType<Button>().ElementAt(3);
        swatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(hex.Text == "#FFD166" && reset.IsEnabled, "Une pastille change la couleur du titre.");
        Require(File.ReadAllLines(Path.Combine(root, "s", "prefs.txt"))[10] == "#FFD166", "La couleur choisie est enregistrée.");

        object picker = launcherType.GetField("colorPicker", Members).GetValue(launcher);
        Func<bool> isOpen = () => (bool)picker.GetType().GetProperty("IsOpen").GetValue(picker);
        open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(300);
        Require(isOpen(), "Le bouton ouvre le sélecteur de couleur.");
        var box = (TextBox)picker.GetType().GetField("hex", Members).GetValue(picker);
        var hue = (Slider)picker.GetType().GetField("hueSlider", Members).GetValue(picker);
        Require(box.Text == "#FFD166", "Le sélecteur part de la couleur actuelle.");
        foreach (string color in new[] { "#3366CC", "#000000", "#FFFFFF", "#7F7F7F", "#FF0000", "#12AB9F" })
        {
            box.Text = color;
            picker.GetType().GetMethod("CommitHex", Members).Invoke(picker, null);
            Require(hex.Text == color, "Couleur exacte : " + color);
        }
        hue.Value = 300;
        Require(hex.Text != "#12AB9F", "La teinte change le titre en direct.");
        string chosen = hex.Text;
        box.Text = "nimporte";
        picker.GetType().GetMethod("CommitHex", Members).Invoke(picker, null);
        Require(hex.Text == chosen && box.Text == chosen, "Un code invalide est ignoré.");
        picker.GetType().GetMethod("Close").Invoke(picker, null);
        Pump(300);
        Require(!isOpen() && File.ReadAllLines(Path.Combine(root, "s", "prefs.txt"))[10] == chosen, "La couleur est enregistrée à la fermeture.");
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(hex.Text == "#F1F1F3" && !reset.IsEnabled, "« Par défaut » rétablit la couleur du titre.");
        Call("Navigate", "Home");
    }

    private void TestDroppedPlugin()
    {
        string repo = Path.Combine(root, "repo");
        Directory.CreateDirectory(Path.Combine(repo, "src"));
        File.WriteAllText(Path.Combine(repo, "package.json"), "{}");
        string plugin = Path.Combine(root, "DropMe");
        Directory.CreateDirectory(plugin);
        File.WriteAllText(Path.Combine(plugin, "index.ts"), "export default definePlugin({ name: \"DropMe\" });");
        string copied = Path.Combine(repo, "src", "userplugins", "DropMe", "index.ts");
        var overlay = (Border)window.FindName("DropOverlay");

        Drag(DragDrop.PreviewDragOverEvent, plugin);
        Pump(400);
        Require(overlay.IsVisible, "Le dossier s’ouvre quand un fichier survole l’application.");
        Drag(DragDrop.PreviewDragLeaveEvent, plugin);
        Pump(800);
        Require(!overlay.IsVisible, "Le dossier disparaît quand le fichier quitte l’application.");

        foreach (bool accept in new[] { false, true })
        {
            Drag(DragDrop.PreviewDragOverEvent, plugin);
            Pump(350);
            var elapsed = Stopwatch.StartNew();
            Drag(DragDrop.PreviewDropEvent, plugin);
            Require(elapsed.ElapsedMilliseconds < 200 && OpenDialog() == null,
                "Le dépôt rend la main avant la question : la souris n’est plus bloquée.");
            bool answered = false;
            var answer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            answer.Tick += (s, e) =>
            {
                var dialog = OpenDialog();
                if (dialog == null || !dialog.IsLoaded) return;
                answer.Stop();
                answered = Descendants(dialog).OfType<TextBlock>().Any(text => text.Text.Contains("DropMe"));
                Descendants(dialog).OfType<Button>().Single(button => button.IsCancel != accept)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            answer.Start();
            for (int i = 0; i < 60 && !answered; i++) Pump(50);
            Pump(700);
            answer.Stop();
            Require(answered && !overlay.IsVisible && File.Exists(copied) == accept,
                accept ? "Le plugin confirmé est copié." : "Le plugin refusé n’est pas copié.");
        }
        Call("Navigate", "Home");
    }

    // A tiny uncompressed RAR5 archive that contains RarPlug/index.ts.
    private const string RarArchive = "UmFyIRoHAQDFGjMyAwEAAOKXjQ8dAgIxBDEghClXZQAAEFJhclBsdWcvaW5kZXgudHNleHBvcnQgZGVmYXVsdCBkZWZpbmVQbHVnaW4oeyBuYW1lOiAiUmFyUGx1ZyIgfSk7GbI6NQMFAAA=";

    private void TestPluginSources()
    {
        string sources = Path.Combine(root, "sources"), plugins = Path.Combine(root, "repo", "src", "userplugins");
        Directory.CreateDirectory(sources);
        Func<string, string, string> write = (name, text) =>
        {
            string file = Path.Combine(sources, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, text);
            return file;
        };
        Func<string, string> plugin = name => "export default definePlugin({ name: \"" + name + "\" });";
        Func<string, string[], string> zip = (name, entries) =>
        {
            string file = Path.Combine(sources, name);
            using (var archive = ZipFile.Open(file, ZipArchiveMode.Create))
                for (int i = 0; i < entries.Length; i += 2)
                    using (var writer = new StreamWriter(archive.CreateEntry(entries[i]).Open())) writer.Write(entries[i + 1]);
            return file;
        };

        Expect("Fichiers à la racine d’un ZIP téléchargé deux fois : un seul dossier propre.",
            zip("RootZip (1).zip", new[] { "index.tsx", "import { a } from \"./authors\";\nimport \"./style.css?managed\";\nimport type { T } from \"./absent\";\n" + plugin("RootZip"),
                "authors.ts", "", "style.css", "" }), "RootZip");
        Expect("ZIP d’un dépôt GitHub : chaque plugin est trouvé, le reste est ignoré.",
            zip("depot.zip", new[] { "depot-main/README.md", "x", "depot-main/One/index.ts", plugin("One"), "depot-main/Two/index.tsx", plugin("Two") }), "One,Two");
        Expect("Dossier « -main » : le nom est nettoyé.", Path.GetDirectoryName(write(@"Solo-main\index.ts", plugin("Solo"))), "Solo");
        Expect("Plugin en un seul fichier.", write("Single.tsx", plugin("Single")), "Single.tsx");
        string rar = Path.Combine(sources, "été & co.rar");
        File.WriteAllBytes(rar, Convert.FromBase64String(RarArchive));
        Expect("Archive RAR.", rar, "RarPlug");
        write(@"seven\SevenPlug\index.ts", plugin("SevenPlug"));
        using (var tar = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-a -cf seven.7z -C seven SevenPlug")
            { WorkingDirectory = sources, UseShellExecute = false, CreateNoWindow = true })) tar.WaitForExit();
        Expect("Archive 7z.", Path.Combine(sources, "seven.7z"), "SevenPlug");

        Expect("Une image n’est pas un plugin.", write("photo.png", "x"), "!PluginIssueNone");
        Expect("Un dossier quelconque n’est pas un plugin.", Path.GetDirectoryName(write(@"Vacances\notes.txt", "x")), "!PluginIssueNone");
        Expect("Un ZIP quelconque n’est pas un plugin.", zip("photos.zip", new[] { "a.png", "x" }), "!PluginIssueNone");
        Expect("Un disque entier est refusé.", Path.GetPathRoot(root), "!PluginIssueNone");
        Expect("index.tsx seul est refusé.", write(@"Loose\index.tsx", plugin("Loose")), "!PluginIssueLoose");
        Expect("Un fichier manquant est signalé avant la copie.", Path.GetDirectoryName(write(@"Broken\index.ts", "import {\n a,\n b } from \"../_authors\";\n" + plugin("Broken"))), "!PluginIssueMissing");
        write(@"Deep\index.ts", "export * from \"./lib/a\";\n" + plugin("Deep"));
        Expect("Un fichier manquant plus loin dans le plugin est signalé.", Path.GetDirectoryName(Path.GetDirectoryName(write(@"Deep\lib\a.ts", "import x from './b';"))), "!PluginIssueMissing");
        Expect("Un plugin déjà installé est conservé.", Path.Combine(root, "DropMe"), "!PluginIssueExists");
        Expect("Un même plugin sous un autre nom est reconnu.", Path.GetDirectoryName(write(@"AutreNom\index.ts", plugin("DropMe"))), "!PluginIssueExists");
        Expect("Un plugin BetterDiscord est reconnu.", write("Old.plugin.js", "module.exports = class {}"), "!PluginIssueBetterDiscord");
        Expect("Le dossier Vencord est refusé.", Path.Combine(root, "repo"), "!PluginIssueVencord");
        Expect("Une archive abîmée est signalée.", write("abime.zip", "pas un zip"), "!PluginIssueArchive");
        Expect("Une archive RAR abîmée est signalée.", write("abime.rar", "pas un rar"), "!PluginIssueArchive");
        Expect("Un ZIP piégé est refusé.", zip("piege.zip", new[] { "../../evade.txt", "x", "index.ts", plugin("Evade") }), "!PluginIssueArchive");
        Expect("Un fichier disparu est signalé.", Path.Combine(sources, "absent.zip"), "!PluginIssueUnreadable");
        Require(!Directory.EnumerateFiles(root, "evade.txt", SearchOption.AllDirectories).Any(), "Le ZIP piégé n’a rien écrit ailleurs.");

        // The whole path, with the real windows.
        string wrong = Answer(new[] { Path.Combine(sources, "photo.png") }, true);
        Require(wrong.Contains("photo.png n’est pas un plugin"), "L’application explique que ce n’est pas un plugin.");
        string mixed = Answer(new[] { Path.Combine(sources, "RootZip (1).zip"), Path.Combine(sources, "photo.png"), rar }, false);
        Require(mixed.Contains("RootZip, RarPlug") && mixed.Contains("photo.png"), "Un dépôt mélangé montre ce qui sera ajouté et ce qui ne le sera pas.");
        Require(File.Exists(Path.Combine(plugins, "RootZip", "style.css")) && File.Exists(Path.Combine(plugins, "RarPlug", "index.ts")) &&
            !File.Exists(Path.Combine(plugins, "index.tsx")), "Les archives sont ajoutées chacune dans leur dossier, jamais à la racine.");
        Pump(400);
        Require(!Directory.EnumerateDirectories(Path.GetTempPath(), "vcm-import-*").Any(folder => Directory.GetCreationTimeUtc(folder) > DateTime.UtcNow.AddMinutes(-1)),
            "Les fichiers temporaires sont supprimés.");
        Call("Navigate", "Home");
    }

    // expected: the plugin names, or "!" and the reason of the refusal.
    private void Expect(string message, string path, string expected)
    {
        string work = Path.Combine(root, "w" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Directory.CreateDirectory(work);
        object selection = Call("InspectPlugins", new[] { path }, Path.Combine(root, "repo", "src", "userplugins"), work, CancellationToken.None);
        string plugins = Fields(selection, "Plugins", "Name"), issues = Fields(selection, "Issues", "Reason");
        string actual = plugins.Length != 0 ? plugins : "!" + issues;
        Require(actual == expected, actual == expected ? message : message + " Obtenu : " + actual);
    }

    private static string Fields(object selection, string list, string field)
    {
        var items = (System.Collections.IEnumerable)selection.GetType().GetField(list).GetValue(selection);
        return String.Join(",", items.Cast<object>().Select(item => (string)item.GetType().GetField(field).GetValue(item)));
    }

    // Imports, answers the window that opens and returns its text.
    private string Answer(string[] paths, bool refuse)
    {
        string text = null;
        var answer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        answer.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            answer.Stop();
            text = String.Join("\n", Descendants(dialog).OfType<TextBlock>().Select(block => block.Text));
            Descendants(dialog).OfType<Button>().Single(button => button.IsCancel == refuse).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        answer.Start();
        var task = (Task)Call("ImportPlugins", new object[] { paths });
        for (int i = 0; i < 200 && !task.IsCompleted; i++) Pump(50);
        answer.Stop();
        if (!task.IsCompleted) throw new TimeoutException("L’import n’a pas terminé.");
        task.GetAwaiter().GetResult();
        return text ?? "";
    }

    private void Drag(RoutedEvent routed, string file)
    {
        var target = (UIElement)window.FindName("Home");
        var args = (DragEventArgs)typeof(DragEventArgs).GetConstructors(Members)[0].Invoke(new object[] {
            new DataObject(DataFormats.FileDrop, new[] { file }), DragDropKeyStates.LeftMouseButton,
            DragDropEffects.Copy | DragDropEffects.Move, target, new Point() });
        args.RoutedEvent = routed;
        target.RaiseEvent(args);
    }

    private Window OpenDialog()
    {
        return Application.Current.Windows.Cast<Window>().FirstOrDefault(w => w.Owner == window && w.IsVisible);
    }

    // Moves a plugin out of Vencord and back while writing in Vencord is refused, like Windows does for an unknown app.
    private void TestProtectedFolder()
    {
        string source = Path.Combine(root, "repo", "src"), plugin = Path.Combine(source, "userplugins", "DropMe"), desk = Path.Combine(root, "dossiers-bureau");
        Directory.CreateDirectory(desk);
        string moved = Path.Combine(desk, "DropMe");
        Directory.Move(plugin, moved);
        var folder = new DirectoryInfo(source);
        var refuse = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User,
            System.Security.AccessControl.FileSystemRights.CreateDirectories | System.Security.AccessControl.FileSystemRights.CreateFiles,
            System.Security.AccessControl.AccessControlType.Deny);
        Action<bool> block = on =>
        {
            var access = folder.GetAccessControl();
            if (on) access.AddAccessRule(refuse); else access.RemoveAccessRule(refuse);
            folder.SetAccessControl(access);
        };
        Func<bool, string> import = protectedByWindows =>
        {
            Set("folderProtection", new Func<bool>(() => protectedByWindows));
            string seen = "";
            bool asked = false;
            var answer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            answer.Tick += (s, e) =>
            {
                var dialog = OpenDialog();
                if (dialog == null || !dialog.IsLoaded) return;
                var buttons = Descendants(dialog).OfType<Button>().ToArray();
                if (!asked) { asked = true; buttons.Single(b => b.Uid == "Primary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return; }
                answer.Stop();
                foreach (string problem in TextFit.Problems((FrameworkElement)dialog.Content)) if (!problem.StartsWith("mot coupé")) seen += "[" + problem + "]";
                seen += String.Join("|", Descendants(dialog).OfType<TextBlock>().Select(text => text.Text)) + "|" +
                    String.Join("|", Descendants(dialog).OfType<TextBox>().Select(text => text.Text)) + "|" +
                    String.Join("|", buttons.Select(b => b.Content as string));
                dialog.Close();
            };
            answer.Start();
            var task = (Task)Call("ImportPlugins", new object[] { new[] { moved } });
            for (int i = 0; i < 100 && !task.IsCompleted; i++) Pump(50);
            answer.Stop();
            Require(task.IsCompleted && !(bool)launcherType.GetField("busy", Members).GetValue(launcher), "L’app reste utilisable après une copie refusée.");
            return seen;
        };
        try
        {
            block(true);
            string blocked = import(true);
            Require(blocked.Contains((string)Call("T", "HelpOpenSecurity")) && blocked.Contains("VCM-WIN-10") && !blocked.Contains("[coupé") &&
                !blocked.Contains((string)Call("T", "HelpRetry")), "La protection des dossiers de Windows est reconnue et expliquée. Obtenu : " + blocked);
            Require(!import(false).Contains("VCM-WIN-10"), "Un autre refus d’accès n’accuse pas cette protection.");
        }
        finally { block(false); }
        Set("folderProtection", new Func<bool>(() => true));
        Require(Part(Explain(new UnauthorizedAccessException("Accès refusé")), "Code") == "VCM-DSK-03", "La protection n’est pas accusée quand l’écriture fonctionne.");
        Require(!Directory.Exists(plugin) && File.Exists(Path.Combine(moved, "index.ts")) && Directory.GetDirectories(source, ".vcm-import-*").Length == 0,
            "Une copie refusée ne laisse rien et garde l’original.");

        // Once writing is allowed, the same move works.
        bool accepted = false;
        var accept = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        accept.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            accept.Stop();
            accepted = true;
            Descendants(dialog).OfType<Button>().Single(b => b.Uid == "Primary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        accept.Start();
        var done = (Task)Call("ImportPlugins", new object[] { new[] { moved } });
        for (int i = 0; i < 100 && !done.IsCompleted; i++) Pump(50);
        accept.Stop();
        Require(accepted && File.Exists(Path.Combine(plugin, "index.ts")), "Un plugin sorti puis remis dans l’app est bien ajouté.");
    }

    private void TestPluginSearch()
    {
        Call("Navigate", "Plugins");
        Pump(600);
        var list = (ItemsControl)window.FindName("PluginList");
        var search = (TextBox)window.FindName("PluginSearch");
        var empty = (TextBlock)window.FindName("PluginEmpty");
        int all = list.Items.Count;
        search.Text = "DRÔP";
        Pump(200);
        Require(all > 1 && list.Items.Count == 1, "La recherche ignore les majuscules et les accents (" + list.Items.Count + " sur " + all + ").");
        var card = (FrameworkElement)list.Items[0];
        Require(card.ActualHeight < 80 && card.ActualWidth < list.ActualWidth * .6,
            "Un seul plugin garde une carte de taille normale (" + card.ActualWidth.ToString("F0") + " x " + card.ActualHeight.ToString("F0") + ").");
        search.Text = "introuvable";
        Pump(200);
        Require(list.Items.Count == 0 && empty.IsVisible && empty.Text.Contains("introuvable"), "Une recherche sans résultat est expliquée.");
        search.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(search), 0,
            System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
        Pump(200);
        Require(search.Text.Length == 0 && list.Items.Count == all && (string)launcherType.GetField("currentPage", Members).GetValue(launcher) == "Plugins",
            "Échap vide la recherche sans quitter la page.");
        Call("Navigate", "Home");
        Pump(300);
    }

    private void TestSidebar()
    {
        var targets = (ListBox)window.FindName("Targets");
        foreach (ListBoxItem row in targets.Items)
        {
            row.ApplyTemplate();
            var open = LogicalDescendants(row).OfType<Button>().ToArray();
            Require(open.Length == (row.Tag == null ? 0 : 1) && open.All(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains(row.Uid)),
                "Bouton Ouvrir seulement pour une édition présente : " + row.Uid);
        }
        // Frequent actions stay visible. Removing Vencord stays last.
        var panel = (StackPanel)((ScrollViewer)((Border)window.FindName("ConsoleSidebar")).Child).Content;
        var names = LogicalDescendants(panel).OfType<Button>().Select(b => b.Name).Where(n => n.Length != 0).ToList();
        var order = new[] { "Apply", "UpdateAll", "Pull", "Install", "CloseDiscordStep", "OpenDiscordStep", "InjectOnly", "SaveWork", "UpdateOnly", "RestoreWork",
            "TerminalButton", "SelfUpdate", "Uninject" };
        Require(names.Where(order.Contains).SequenceEqual(order) && names.Last() == "Uninject", "La maintenance garde toutes ses actions, dans le bon ordre.");
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> LogicalDescendants(DependencyObject node)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var inner in LogicalDescendants(child)) yield return inner;
        }
    }

    private void TestRecovery()
    {
        string plugins = Path.Combine(root, "repo", "src", "userplugins");
        string output = "\u001b[33m▲ [WARNING] attention\n\n    src/userplugins/One/index.ts:1:2:\n\n\u001b[31m✘ \u001b[41;31m[\u001b[41;97mERROR\u001b[41;31m]\u001b[0m Could not resolve \"../x\"\n\n    src/userplugins/DropMe/lib/a b.ts:10:24:\n      code\n" +
            "✘ [ERROR] Expected\n\n    src\\userplugins\\_authors.ts:1:1:\n✘ [ERROR] Autre\n\n    src/plugins/officiel/index.ts:1:1:\n";
        var broken = (string[])Call("BrokenPlugins", output, plugins);
        Require(broken.SequenceEqual(new[] { "DropMe" }), "Seul le plugin en erreur est désigné. Obtenu : " + String.Join(",", broken));
        string aside = Path.Combine(plugins, ".vencord-disabled-DropMe"), normal = Path.Combine(plugins, "DropMe");
        Call("MovePlugin", normal, aside);
        Call("Navigate", "Plugins");
        Pump(500);
        var list = (ItemsControl)window.FindName("PluginList");
        var button = list.Items.Cast<DependencyObject>().SelectMany(Descendants).OfType<Button>().Single(b => (b.Content as string) == (string)Call("T", "PluginReactivate"));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(500);
        Require(File.Exists(Path.Combine(normal, "index.ts")) && !Directory.Exists(aside), "Un plugin mis de côté se réactive avec ses fichiers.");

        string vencord = Path.Combine(root, "dossiers", "Vencord"), other = Path.Combine(root, "dossiers", "Bureau");
        Directory.CreateDirectory(Path.Combine(vencord, "src", "plugins"));
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(vencord, "package.json"), "{}");
        foreach (string choice in new[] { vencord, Path.GetDirectoryName(vencord), Path.Combine(vencord, "src", "plugins") })
            Require((string)Call("FindVencordFolder", choice) == vencord, "Dossier Vencord retrouvé depuis " + Path.GetFileName(choice) + ".");
        File.WriteAllText(Path.Combine(other, "photo.png"), "x");
        string before = (string)launcherType.GetField("repo", Members).GetValue(launcher);
        bool warned = false;
        var close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        close.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            close.Stop();
            var buttons = Descendants(dialog).OfType<Button>().ToArray();
            warned = buttons.Length == 1;
            buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        close.Start();
        Call("ChangeRepo", other);
        close.Stop();
        Require(warned && (string)launcherType.GetField("repo", Members).GetValue(launcher) == before, "Un mauvais dossier est refusé, sans bouton pour continuer.");
        // ChangeRepo reads the fixture again, which is not a real Vencord folder.
        Set("repoValid", true);
        Call("Navigate", "Home");
    }

    private Exception Failure(string command, int code, string output)
    {
        var assembly = launcherType.Assembly;
        object result = Activator.CreateInstance(assembly.GetType("CommandResult"));
        result.GetType().GetField("Code").SetValue(result, code);
        result.GetType().GetField("Output").SetValue(result, output);
        result.GetType().GetField("Error").SetValue(result, "");
        return (Exception)Activator.CreateInstance(assembly.GetType("CommandException"), "La commande a échoué.", result, command);
    }

    private object Explain(Exception error) { return Call("ExplainError", error); }
    private static string Part(object help, string name) { return (string)help.GetType().GetField(name).GetValue(help); }

    private void TestErrorHelp()
    {
        // code | command | exit code | real message
        string[] cases = {
            "NET-01|git clone|128|fatal: unable to access 'https://github.com/Vendicated/Vencord.git/': Could not resolve host: github.com",
            "NET-01|pnpm install|1|ERR_PNPM_META_FETCH_FAIL GET https://registry.npmjs.org/x: request failed, reason: getaddrinfo ENOTFOUND registry.npmjs.org",
            "NET-02|git fetch|128|error: RPC failed; curl 56 Recv failure: Connection was reset",
            "NET-02|pnpm install|1|WARN GET https://registry.npmjs.org/x error (ETIMEDOUT)",
            "NET-04|git clone|128|fatal: unable to access 'https://github.com/': SSL certificate problem: certificate is not yet valid",
            "NET-05|git clone|128|fatal: unable to access 'https://github.com/': CONNECT tunnel failed, response 407",
            "NET-06|pnpm install|1|ERR_PNPM_FETCH_429 GET https://registry.npmjs.org/x: Too Many Requests - 429",
            "NET-07|git fetch|128|fatal: unable to access 'https://github.com/': The requested URL returned error: 503",
            "NET-08|pnpm install|1|ERR_PNPM_NO_MATCHING_VERSION No matching version found for x@9",
            "DSK-01|pnpm install|1|ERR_PNPM_ENOSPC  ENOSPC: no space left on device, write",
            "DSK-02|pnpm install|1|EPERM: operation not permitted, rename 'C:\\a' -> 'C:\\b'",
            "DSK-02|pnpm build|1|EBUSY: resource busy or locked, unlink 'dist/patcher.js'",
            "DSK-03|pnpm build|1|Error: EACCES: permission denied, open 'dist/renderer.js'",
            "DSK-04|git clone|128|error: unable to create file src/a/b.ts: Filename too long",
            "WIN-06|pnpm build|1|Operation did not complete successfully because the file contains a virus or potentially unwanted software.",
            "PLG-02|pnpm build|1|✘ [ERROR] Cannot read properties of undefined (reading 'replace') [plugin glob-plugins]",
            "PLG-02|pnpm build|1|✘ [ERROR] Could not resolve \"./userplugins/Vide\"\n\n    import-plugins:~plugins:184:17:",
            "PLG-02|pnpm build|1|✘ [ERROR] No matching export in \"src/userplugins/authors.ts\" for import \"default\"",
            "PLG-02|pnpm build|1|✘ [ERROR] No loader is configured for \".zip\" files: src/userplugins/plugin.zip",
            "PLG-03|pnpm build|1|✘ [ERROR] Could not resolve \"../_authors\"\n\n    src/userplugins/X/index.tsx:1:14:",
            "PLG-01|pnpm build|1|✘ [ERROR] Expected \";\" but found \"x\"\n\n    src/userplugins/X/index.tsx:1:14:",
            "NOD-01|pnpm install|1|ERR_PNPM_UNSUPPORTED_ENGINE  Unsupported environment (bad pnpm and/or Node.js version)",
            "NOD-02|pnpm build|134|FATAL ERROR: Reached heap limit Allocation failed - JavaScript heap out of memory",
            "NOD-03|pnpm build|1|Error [ERR_MODULE_NOT_FOUND]: Cannot find package 'esbuild' imported from build.mjs",
            "PNP-01|pnpm install|1|ERR_PNPM_OUTDATED_LOCKFILE  Cannot install with \"frozen-lockfile\"",
            "PNP-02|pnpm install|1|ERR_PNPM_TARBALL_INTEGRITY  Got unexpected checksum",
            "PNP-04|pnpm install|1|ERR_PNPM_BAD_PM_VERSION  This project is configured to use v10.4.1 of pnpm",
            "GIT-01|git merge|1|error: Your local changes to the following files would be overwritten by merge:",
            "GIT-02|git merge --ff-only|128|fatal: Not possible to fast-forward, aborting.",
            "GIT-03|git stash|128|fatal: Unable to create 'C:/x/.git/index.lock': File exists.",
            "GIT-04|git status|128|fatal: detected dubious ownership in repository at 'C:/x'",
            "GIT-05|git status|128|fatal: not a git repository (or any of the parent directories): .git",
            "GIT-06|git fetch|128|fatal: could not read Username for 'https://github.com': terminal prompts disabled",
            "GIT-07|git fetch|128|fatal: couldn't find remote ref main",
            "WIN-01|❯ foo|9009|'foo' n’est pas reconnu en tant que commande interne", "WIN-01|❯ foo|1|'foo' is not recognized as an internal or external command",
            "WIN-03|winget install|1602|", "WIN-04|winget install|3010|", "WIN-05|winget install|1618|", "WIN-08|node x|-1073741819|", "WIN-09|pnpm build|-1073741510|",
            "BLD-00|pnpm build|1|✘ [ERROR] autre chose\n\n    src/api/x.ts:1:1:", "PNP-00|pnpm install|1|quelque chose", "GIT-00|git fetch|1|quelque chose",
            "WIN-00|winget install|1|quelque chose", "DIS-00|VencordInstallerCli|1|quelque chose", "CMD-00|❯ exit 5|5|" };
        foreach (string entry in cases)
        {
            var parts = entry.Split(new[] { '|' }, 4);
            var help = Explain(Failure(parts[1], Int32.Parse(parts[2]), parts[3]));
            if (Part(help, "Code") != "VCM-" + parts[0] || Part(help, "Meaning").Length < 10 || Part(help, "Solution").Length < 10)
                throw new InvalidOperationException("Attendu VCM-" + parts[0] + ", obtenu " + Part(help, "Code") + " : " + parts[3]);
        }
        Console.WriteLine("OK  " + cases.Length + " erreurs reçoivent la bonne explication et une solution.");
        var integrity = Explain(new InvalidOperationException((string)Call("T", "InstallerIntegrity")));
        Require(Part(integrity, "Code") == "VCM-DIS-01" && Part(integrity, "Solution").Contains("VencordInstallerCli.exe"),
            "Une empreinte de CLI incorrecte ouvre l’aide de récupération du cache.");
        Require(Part(Explain(new IOException("Espace insuffisant sur le disque.")), "Code") == "VCM-DSK-01" &&
            Part(Explain(new InvalidOperationException((string)Call("T", "MissingDiscord"))), "Code") == "VCM-APP-MissingDiscord" &&
            Part(Explain(new Exception("xyz")), "Code") == "VCM-GEN-00", "Les erreurs de Windows, de l’app et inconnues ont aussi un code.");

        string home = root;
        // Split so that secret scanners do not mistake this fake value for a real token.
        string token = "gh" + "p_" + new string('a', 36);
        var leak = Failure("git fetch https://moi:motdepasse@exemple.fr", 1, "fatal: erreur " + home + "\\a " + home.Replace('\\', '/') + "/b C:\\Users\\Autre Nom\\c\n" +
            "fatal: esbuild@0.28.2 jean.test@exemple.com " + token + "\nfatal: NPM_TOKEN=abc123 \"password\": \"deux mots\" Authorization: Bearer xyz789\nfatal: ```\n" + new string('z', 4000));
        string report = (string)Call("ErrorReport", leak, Explain(leak), "Étape");
        foreach (string secret in new[] { home, home.Replace('\\', '/'), "Autre Nom", "motdepasse", "jean.test", token, "abc123", "deux mots", "xyz789" })
            if (report.IndexOf(secret, StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Donnée non masquée : " + secret);
        Require(report.Length < 2000 && report.Split(new[] { "```" }, StringSplitOptions.None).Length == 3 && report.EndsWith("```"),
            "Le rapport masque les données privées, tient dans un message Discord et garde son bloc de code.");
        Require(report.Contains("VCM-GIT-00") && report.Contains("esbuild@0.28.2") &&report.Contains("Windows 1") && report.Contains("exit 1"), "Le rapport contient le code et les versions.");

        string plugins = Path.Combine(root, "mal-places");
        Directory.CreateDirectory(Path.Combine(plugins, "Double", "Double"));
        Directory.CreateDirectory(Path.Combine(plugins, "Bon"));
        Directory.CreateDirectory(Path.Combine(plugins, ".cache"));
        string code = "definePlugin({ name: \"X\" })";
        foreach (string name in new[] { "index.tsx", "Seul.tsx", "index.ts", @"Bon\index.ts", @"Double\Double\index.ts" }) File.WriteAllText(Path.Combine(plugins, name), code);
        foreach (string name in new[] { "authors.ts", "README.md", "plugin.zip", "style.css", "_authors.ts" }) File.WriteAllText(Path.Combine(plugins, name), "x");
        var found = (string[])Call("MisplacedItems", plugins);
        Array.Sort(found, StringComparer.Ordinal);
        Require(found.SequenceEqual(new[] { "Double", "README.md", "authors.ts", "index.tsx", "plugin.zip" }),
            "Seuls les éléments mal placés sont trouvés. Obtenu : " + String.Join(",", found));
        var remove = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        remove.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            remove.Stop();
            Descendants(dialog).OfType<Button>().Single(button => button.Uid == "Primary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        remove.Start();
        Call("OfferToRemoveMisplaced", plugins);
        remove.Stop();
        string kept = Directory.GetDirectories(Path.Combine(plugins, ".fichiers-retires")).Single();
        Require(((string[])Call("MisplacedItems", plugins)).Length == 0 && File.Exists(Path.Combine(kept, "index.tsx")) &&
            File.Exists(Path.Combine(kept, "Double", "Double", "index.ts")) && File.Exists(Path.Combine(plugins, "Bon", "index.ts")),
            "Les éléments mal placés sont enlevés et gardés, les bons plugins restent.");
    }

    private void TestUpdatePage()
    {
        var read = launcherType.GetMethod("ReadRelease", Members);
        object update = read.Invoke(null, new object[] { "{\"tag_name\":\"v99.1.0\",\"body\":\"## Nouveau\\r\\n- **Un** [lien](https://example.com)\",\"assets\":[{\"name\":\"VencordManager.exe\",\"size\":2097152,\"digest\":\"sha256:" +
            new string('a', 64) + "\",\"browser_download_url\":\"https://github.com/smehk/vencord-manager-downloads/releases/download/v99.1.0/VencordManager.exe\"}]}" });
        var page = (Border)window.FindName("UpdatePage");
        Set("availableUpdate", update);
        Set("updatePagePending", true);
        Set("busy", true);
        Call("ShowUpdateWhenIdle");
        Require(!page.IsVisible, "La page de mise à jour attend la fin de la tâche en cours.");
        Set("busy", false);
        Call("ShowUpdateWhenIdle");
        Pump(400);
        var notes = Descendants((StackPanel)window.FindName("UpdateNotes")).OfType<TextBlock>().Select(text => text.Text).ToArray();
        Require(page.IsVisible && ((TextBlock)window.FindName("UpdateTo")).Text == "99.1.0" &&
            notes.SequenceEqual(new[] { "Nouveau", "•", "Un lien" }), "La page de mise à jour affiche la version et ses notes.");
        ((Button)window.FindName("UpdateLater")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(400);
        Call("ShowUpdateWhenIdle");
        Require(!page.IsVisible, "« Plus tard » ferme la page sans la rouvrir.");
        Set("availableUpdate", null);
    }

    private void TestTargetedRestart()
    {
        var target = MakeEdition();
        var other = MakeEdition();
        using (var targetProcess = Start(target))
        using (var otherProcess = Start(other))
        {
            try
            {
                Apply(target, false);
                Require(targetProcess.HasExited, "Le client cible resté en arrière-plan est arrêté.");
                Require(!otherProcess.HasExited, "L’autre édition reste ouverte.");
                Require(Status() == "Applied" && File.Exists(Path.Combine(target.Resources, "_app.asar")),
                    "L’installation simulée réussit pour l’édition cible.");
                Require(File.ReadAllText(Path.Combine(target.Root, "restarted.txt")) == Path.GetFileName(target.Executable)
                    && Running(target), "Le lanceur redémarre la bonne édition.");
                Require(!File.Exists(Path.Combine(other.Root, "installer-ran.txt"))
                    && !File.Exists(Path.Combine(other.Root, "restarted.txt")), "Aucune action sur l’autre édition.");
            }
            finally
            {
                StopFixture(target);
                StopFixture(other);
            }
        }
    }

    private void TestCanceledConfirmation()
    {
        var target = MakeEdition();
        using (var process = Start(target))
        {
            bool sawConfirmation = false;
            var clickCancel = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            clickCancel.Tick += (s, e) =>
            {
                var dialog = OpenDialog();
                if (dialog == null) return;
                sawConfirmation = Descendants(dialog).OfType<TextBlock>().Any(text => text.Text.Contains(target.Name));
                var cancel = Descendants(dialog).OfType<Button>().Single(button => button.IsCancel);
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            try
            {
                clickCancel.Start();
                Apply(target, true);
                Require(sawConfirmation && Status() == "Canceled", "La confirmation nomme la cible et permet d’annuler.");
                Require(!process.HasExited && !File.Exists(Path.Combine(target.Root, "installer-ran.txt")),
                    "Après annulation, le client reste ouvert et l’installateur ne démarre pas.");
            }
            finally
            {
                clickCancel.Stop();
                StopFixture(target);
            }
        }
    }

    private void TestFalseInstallerSuccess()
    {
        var target = MakeEdition();
        File.WriteAllText(Path.Combine(target.Root, "installer-no-change"), "");
        string help = null;
        var close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        close.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            close.Stop();
            help = Descendants(dialog).OfType<TextBox>().Single().Text;
            Descendants(dialog).OfType<Button>().Single(button => button.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        close.Start();
        Apply(target, false, false);
        for (int i = 0; i < 40 && help == null; i++) Pump(50);
        close.Stop();
        Require(help != null && help.Contains("VCM-DIS-02"), "Un échec du CLI explique l’état de l’édition.");
        Require(File.Exists(Path.Combine(target.Root, "installer-ran.txt")) && Status() == "Failed",
            "Le Manager signale l’échec quand l’installateur renvoie zéro sans appliquer Vencord.");
        Require(!File.Exists(Path.Combine(target.Root, "restarted.txt")) && !Running(target),
            "Une édition fermée au départ reste fermée.");
    }

    private sealed class EditionFixture
    {
        public string Name;
        public string Root;
        public string Resources;
        public string Executable;
        public object Edition;
    }

    private EditionFixture MakeEdition(string label = null)
    {
        string name = "VcmQa" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string folder = Path.Combine(root, name);
        string version = Path.Combine(folder, "app-1.0.0");
        string resources = Path.Combine(version, "resources");
        Directory.CreateDirectory(resources);
        File.WriteAllBytes(Path.Combine(resources, "app.asar"), FixtureAsar.Original());
        string executable = Path.Combine(version, name + ".exe");
        File.Copy(stub, executable);
        File.Copy(stub, Path.Combine(folder, "Update.exe"));
        return new EditionFixture { Name = name, Root = folder, Resources = resources, Executable = executable,
            Edition = Call("FindEdition", label ?? name, folder, name) };
    }

    private void Apply(EditionFixture fixture, bool warn, bool wasRunning = true)
    {
        Set("warnBeforeClosingDiscord", warn);
        var run = new Func<Task>(() => (Task)Call("ChangeInstallation", fixture.Edition, false, wasRunning, true));
        var task = (Task)Call("InApplyWorkflow", run);
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted && deadline.Elapsed < TimeSpan.FromSeconds(12)) Pump(30);
        if (!task.IsCompleted) throw new TimeoutException("Le scénario Discord n’a pas terminé dans le délai prévu.");
        task.GetAwaiter().GetResult();
    }

    private static Process Start(EditionFixture fixture)
    {
        return Process.Start(new ProcessStartInfo(fixture.Executable) { UseShellExecute = false, CreateNoWindow = true });
    }

    private static bool Running(EditionFixture fixture)
    {
        for (int i = 0; i < 30; i++)
        {
            var processes = Process.GetProcessesByName(fixture.Name);
            try
            {
                if (processes.Any(process => MatchesFixture(process, fixture))) return true;
            }
            finally { foreach (var process in processes) process.Dispose(); }
            Pump(30);
        }
        return false;
    }

    private static void StopFixture(EditionFixture fixture)
    {
        foreach (var process in Process.GetProcessesByName(fixture.Name))
        using (process)
        {
            if (!MatchesFixture(process, fixture)) continue;
            try { process.Kill(); process.WaitForExit(2000); }
            catch (InvalidOperationException) { if (!process.HasExited) throw; }
        }
    }

    private static bool MatchesFixture(Process process, EditionFixture fixture)
    {
        try
        {
            if (process.HasExited) return false;
            var main = process.MainModule;
            return main != null && String.Equals(main.FileName, fixture.Executable, StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
        catch (NullReferenceException) { return false; }
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var inner in Descendants(child)) yield return inner;
        }
    }

    // Une mise à jour qui échoue remet les modifications mises de côté.
    private void TestFailedUpdateKeepsChanges()
    {
        string clone = Directory.CreateDirectory(Path.Combine(root, "branche-locale")).FullName;
        string file = Path.Combine(clone, "reglage.txt");
        File.WriteAllText(file, "origine");
        foreach (string arguments in new[] { "init -q", "add reglage.txt",
            "-c user.name=test -c user.email=test@localhost -c commit.gpgsign=false commit -q -m base" })
            using (var git = Process.Start(new ProcessStartInfo("git", arguments)
                { WorkingDirectory = clone, UseShellExecute = false, CreateNoWindow = true }))
            {
                git.WaitForExit();
                if (git.ExitCode != 0) throw new InvalidOperationException("git " + arguments);
            }
        File.WriteAllText(file, "modifié");
        object previousRepo = launcherType.GetField("repo", Members).GetValue(launcher);
        object previousStash = launcherType.GetField("autoStash", Members).GetValue(launcher);
        object previousOperation = launcherType.GetField("operation", Members).GetValue(launcher);
        try
        {
            Set("repo", clone);
            Set("autoStash", true);
            Set("operation", new System.Threading.CancellationTokenSource());
            var task = (System.Threading.Tasks.Task)Call("UpdateRepository");
            for (int i = 0; i < 300 && !task.IsCompleted; i++) Pump(50);
            Require(task.IsFaulted && task.Exception.InnerException.Message == (string)Call("T", "NoUpstream"),
                "Une branche sans suivi distant refuse la mise à jour." + (task.IsFaulted ? " [" + task.Exception.InnerException.Message + "]" : ""));
            Require(File.ReadAllText(file) == "modifié", "Après l’échec, les modifications sont de nouveau en place.");
        }
        finally
        {
            Set("repo", previousRepo);
            Set("autoStash", previousStash);
            Set("operation", previousOperation);
        }
    }

    private string Status() { return (string)launcherType.GetField("statusKey", Members).GetValue(launcher); }
    private void Set(string name, object value) { launcherType.GetField(name, Members).SetValue(launcher, value); }
    private object Call(string name, params object[] args) { return launcherType.GetMethod(name, Members).Invoke(launcher, args); }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("OK  " + message);
    }
}
