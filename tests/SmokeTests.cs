using System;
using System.Diagnostics;
using System.IO;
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
                var dialog = Application.Current.Windows.Cast<Window>().FirstOrDefault(w => w.Owner == window && w.IsVisible);
                if (dialog == null) return;
                var body = (StackPanel)dialog.Content;
                var text = (TextBlock)body.Children[0];
                sawConfirmation = text.Text.Contains(target.Name);
                var buttons = (WrapPanel)body.Children[1];
                var cancel = buttons.Children.OfType<Button>().Single(button => button.IsCancel);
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
