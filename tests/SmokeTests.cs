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

internal sealed class SmokeTests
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
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var tests = new SmokeTests(args[0], args[1], args[2]);
            tests.Run();
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private SmokeTests(string binary, string root, string stub)
    {
        this.root = root;
        this.stub = stub;
        launcherType = Assembly.Load(File.ReadAllBytes(binary)).GetType("Launcher", true);
        launcher = Activator.CreateInstance(launcherType, true);
        window = (Window)launcherType.GetField("window", Members).GetValue(launcher);
        string preferences = Path.Combine(root, "s", "prefs.txt");
        Set("preferencesFile", preferences);
        Set("firstSetupCompleted", true);
        string repo = Path.Combine(root, "repo");
        Directory.CreateDirectory(Path.Combine(repo, "dist"));
        File.WriteAllText(Path.Combine(repo, "dist", "patcher.js"), "test fixture");
        Set("repo", repo);
        Set("repoValid", true);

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
            TestTitleColor();
            TestDroppedPlugin();
            TestPluginSources();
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
        object selection = Call("InspectPlugins", new[] { path }, Path.Combine(root, "repo", "src", "userplugins"), work);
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
        Apply(target, false, false);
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

    private EditionFixture MakeEdition()
    {
        string name = "VcmQa" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string folder = Path.Combine(root, name);
        string version = Path.Combine(folder, "app-1.0.0");
        string resources = Path.Combine(version, "resources");
        Directory.CreateDirectory(resources);
        File.WriteAllText(Path.Combine(resources, "app.asar"), new string('x', 128));
        string executable = Path.Combine(version, name + ".exe");
        File.Copy(stub, executable);
        File.Copy(stub, Path.Combine(folder, "Update.exe"));
        return new EditionFixture { Name = name, Root = folder, Resources = resources, Executable = executable,
            Edition = Call("FindEdition", name, folder, name) };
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
        try { return !process.HasExited && String.Equals(process.MainModule.FileName, fixture.Executable, StringComparison.OrdinalIgnoreCase); }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var inner in Descendants(child)) yield return inner;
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
