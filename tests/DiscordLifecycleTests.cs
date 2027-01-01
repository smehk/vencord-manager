using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class SmokeTests
{
    private void TestDiscordDetectionAndLaunch()
    {
        TestDiscordLocations();
        TestDiscordHomonym();
        TestDiscordLaunches();
    }

    private void TestDiscordLocations()
    {
        string standard = CreateDiscordLocation("Discord", "Discord");
        Call("FindTargets");
        Call("RenderTargets");
        Require(PatchBadge("Stable", "Detected") && PatchBadge("PTB", "NotDetected"),
            "Installation standard détectée et édition absente distinguée.");

        string config = Path.Combine(standard, "launcher_settings.toml");
        string phoenix = Directory.CreateDirectory(Path.Combine(standard, "phoenix-2.0.101321")).FullName;
        File.Copy(stub, Path.Combine(phoenix, "Discord.exe"));
        File.Copy(stub, Path.Combine(standard, "Discord.exe"));
        File.WriteAllText(config, "distribution = \"phoenix\"");
        Call("FindTargets");
        Call("RenderTargets");
        var clients = (ListBox)window.FindName("Targets");
        clients.SelectedItem = clients.Items.Cast<ListBoxItem>().Single(item => item.Uid == "Stable");
        Require(PatchBadge("Stable", "StablePhoenix") && Call("SelectedTarget") == null &&
            !((Button)window.FindName("Apply")).IsEnabled, "Stable Phoenix bloque le patch classique.");
        var dashboard = (Border)window.FindName("Dashboard");
        var toggle = (Button)window.FindName("DashboardToggle");
        var console = (RichTextBox)window.FindName("Log");
        Require(((TextBlock)window.FindName("DashboardClient")).Text.Contains("Phoenix") &&
            ((TextBlock)window.FindName("ConsoleGuidance")).Text.Contains("2.0.101321"), "Le résumé indique Phoenix et sa version.");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(dashboard.Visibility == Visibility.Collapsed && console.Visibility == Visibility.Visible, "Console agrandie sans masquer le journal.");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(dashboard.Visibility == Visibility.Visible && console == window.FindName("Log"), "Résumé restauré avec le même journal.");
        File.Delete(config);
        Call("FindTargets");
        Call("RenderTargets");
        Require(PatchBadge("Stable", "Detected"), "Retour à Stable classique après changement de distribution.");
        Call("WritePreferences");
        string preferences = Path.Combine(root, "s", "prefs.txt");
        string[] legacy = File.ReadAllLines(preferences).Take(15).ToArray();
        File.WriteAllLines(preferences, legacy);
        Call("LoadPreferences");
        string custom = CreateDiscordLocation("Dossier Discord personnalisé", "Discord");
        File.Delete(Path.Combine(custom, "Update.exe"));
        Require(!(bool)Call("SetDiscordLocation", 1, custom) && (bool)Call("SetDiscordLocation", 0, custom),
            "Dossier personnalisé sans Update.exe accepté pour le bon exécutable et refusé pour une autre édition.");

        var values = File.ReadAllLines(preferences);
        var locations = (string[])launcherType.GetField("discordLocations", Members).GetValue(launcher);
        Array.Clear(locations, 0, locations.Length);
        Call("LoadPreferences");
        Call("FindTargets");
        Call("RenderTargets");
        var stable = ((ListBox)window.FindName("Targets")).Items.Cast<ListBoxItem>().Single(row => row.Uid == "Stable");
        Require(values.Length == 16 && values.Take(15).SequenceEqual(legacy) && locations[0] == custom &&
            ((string)stable.ToolTip).StartsWith(custom, StringComparison.OrdinalIgnoreCase),
            "Préférences existantes conservées et chemin personnalisé relu à la dernière ligne.");

        string updaterOnly = Directory.CreateDirectory(Path.Combine(root, "update-only")).FullName;
        File.Copy(stub, Path.Combine(updaterOnly, "Update.exe"));
        Require(!(bool)Call("SetDiscordLocation", 0, updaterOnly), "Update.exe seul est refusé sans l’exécutable attendu.");
        File.Copy(stub, Path.Combine(updaterOnly, "Discord.exe"));
        Require((bool)Call("SetDiscordLocation", 0, updaterOnly), "Update.exe et l’exécutable attendu valident le dossier sans resources.");

        var info = new DirectoryInfo(standard);
        var denied = info.GetAccessControl(AccessControlSections.Access);
        string original = denied.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        using (var user = WindowsIdentity.GetCurrent())
            denied.AddAccessRule(new FileSystemAccessRule(user.User, FileSystemRights.ListDirectory, AccessControlType.Deny));
        try
        {
            info.SetAccessControl(denied);
            Call("SetDiscordLocation", 0, null);
            Require(PatchBadge("Stable", "DiscordFolderDenied") && PatchBadge("PTB", "NotDetected"),
                "ACL de refus : accès au dossier Discord distingué d’une édition absente.");
        }
        finally
        {
            denied.SetSecurityDescriptorSddlForm(original, AccessControlSections.Access);
            info.SetAccessControl(denied);
        }
        Call("FindTargets");
        Call("RenderTargets");
        Require(PatchBadge("Stable", "Detected"), "ACL temporaire retirée : installation standard de nouveau détectée.");
    }

    private string CreateDiscordLocation(string name, string executable)
    {
        string folder = Path.Combine(root, name);
        string app = Path.Combine(folder, "app-1.0.0");
        string resources = Directory.CreateDirectory(Path.Combine(app, "resources")).FullName;
        File.WriteAllBytes(Path.Combine(resources, "app.asar"), FixtureAsar.Original());
        File.Copy(stub, Path.Combine(folder, "Update.exe"));
        File.Copy(stub, Path.Combine(app, executable + ".exe"));
        return folder;
    }

    private void TestDiscordHomonym()
    {
        var target = MakeEdition();
        string homonymRoot = CreateDiscordLocation("Homonyme", target.Name);
        string foreign = Path.Combine(homonymRoot, "app-1.0.0", Path.GetFileName(target.Executable));
        using (var own = Start(target))
        using (var other = Process.Start(new ProcessStartInfo(foreign) { UseShellExecute = false, CreateNoWindow = true }))
        try
        {
            string report = null;
            var click = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            click.Tick += (s, e) =>
            {
                var dialog = OpenDialog();
                if (dialog == null || !dialog.IsLoaded) return;
                report = Descendants(dialog).OfType<TextBox>().Single().Text;
                Descendants(dialog).OfType<Button>().Single(button => button.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            click.Start();
            try
            {
                WaitDiscord((Task)Call("RunDiscordStep", false, target.Edition));
                var elapsed = Stopwatch.StartNew();
                while (report == null && elapsed.Elapsed < TimeSpan.FromSeconds(4)) Pump(30);
                Require(report != null && report.Contains((string)Call("T", "OtherDiscordProcess")) && !other.HasExited && !own.HasExited,
                    "Processus homonyme signalé, aucun des deux clients simulés fermé.");
            }
            finally { click.Stop(); }
        }
        finally
        {
            foreach (var process in new[] { own, other })
                if (!process.HasExited) { process.Kill(); process.WaitForExit(3000); }
        }
    }

    private void TestDiscordLaunches()
    {
        var normal = MakeEdition("Stable");
        string unexpected = null;
        var guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        guard.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            unexpected = String.Join(" ", Descendants(dialog).OfType<TextBox>().Select(box => box.Text));
            Descendants(dialog).OfType<Button>().Single(button => button.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        guard.Start();
        try
        {
            Apply(normal, false, true);
            WaitForClientLog(normal);
            if (unexpected != null) throw new Exception("Relance normale, dialogue inattendu : " + unexpected);
            Require(Status() == "Applied" && Running(normal) && LaunchCount(normal, "restart") == 1 && LaunchCount(normal, "client") == 1,
                "Appliquer confirme la relance normale : 1 lancement de Update.exe, 1 client.");
            File.WriteAllText(Path.Combine(normal.Root, "fixture-activate-hidden"), "");
            WaitDiscord((Task)Call("RunDiscordStep", true, normal.Edition));
            var elapsed = Stopwatch.StartNew();
            while ((!File.Exists(Path.Combine(normal.Root, "activated.txt")) || CountFixtureClients(normal) != 1) &&
                elapsed.Elapsed < TimeSpan.FromSeconds(3)) Pump(30);
            Require(File.Exists(Path.Combine(normal.Root, "activated.txt")) && LaunchCount(normal, "restart") == 2 &&
                LaunchCount(normal, "client") == 1 && CountFixtureClients(normal) == 1,
                "Ouvrir un client caché : 1 demande au lanceur, 1 seul client reste actif.");
        }
        finally
        {
            guard.Stop();
            StopFixture(normal);
        }

        TestRestoreDiscordWindow();

        var delayed = MakeEdition("PTB");
        try
        {
            File.WriteAllText(Path.Combine(delayed.Root, "restart-delay.txt"), "1100");
            var task = (Task)Call("RunDiscordStep", true, delayed.Edition);
            Require(!task.IsCompleted && Status() == "RestartingDiscord", "Ouvrir affiche l’état de redémarrage pendant l’attente.");
            WaitDiscord(task);
            WaitForClientLog(delayed);
            Require(Status() == "Done" && Running(delayed) && LaunchCount(delayed, "restart") == 1 && LaunchCount(delayed, "client") == 1,
                "Relance retardée dans le délai : 1 lancement de Update.exe, 1 client.");
        }
        finally { StopFixture(delayed); }

        var direct = MakeEdition("Dev");
        try
        {
            File.Delete(Path.Combine(direct.Root, "Update.exe"));
            WaitDiscord((Task)Call("RunDiscordStep", true, direct.Edition));
            WaitForClientLog(direct);
            Require(Running(direct) && LaunchCount(direct, "restart") == 0 && LaunchCount(direct, "client") == 1,
                "Sans Update.exe : l’exécutable validé démarre directement, une seule fois.");
        }
        finally { StopFixture(direct); }

        TestRestartRetry(false);
        TestRestartRetry(true);
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);

    private static int CountFixtureClients(EditionFixture target)
    {
        var processes = Process.GetProcessesByName(target.Name);
        try { return processes.Count(process => MatchesFixture(process, target)); }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    private void TestRestoreDiscordWindow()
    {
        var target = MakeEdition("Stable");
        File.WriteAllText(Path.Combine(target.Root, "fixture-window"), "");
        using (var process = Start(target))
        try
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed < TimeSpan.FromSeconds(5))
            {
                process.Refresh();
                if (IsIconic(process.MainWindowHandle)) break;
                Pump(30);
            }
            IntPtr handle = process.MainWindowHandle;
            if (!IsIconic(handle)) throw new Exception("Fenêtre Discord simulée indisponible.");
            WaitDiscord((Task)Call("RunDiscordStep", true, target.Edition));
            elapsed.Restart();
            while (IsIconic(handle) && elapsed.Elapsed < TimeSpan.FromSeconds(3)) Pump(30);
            Require(!IsIconic(handle) && LaunchCount(target, "restart") == 0 && LaunchCount(target, "client") == 1,
                "Ouvrir restaure la fenêtre réduite : aucun nouveau processus lancé.");
        }
        finally { StopFixture(target); }
    }

    private void TestRestartRetry(bool stillStarting)
    {
        var failed = MakeEdition("Canary");
        string fail = Path.Combine(failed.Root, "fail-restart");
        if (stillStarting) File.WriteAllText(Path.Combine(failed.Root, "hold-restart"), "");
        else File.WriteAllText(fail, "");
        Set("discordLaunchTimeout", TimeSpan.FromMilliseconds(800));
        bool reported = false;
        string unexpected = null;
        var click = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        click.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            var buttons = Descendants(dialog).OfType<Button>().ToArray();
            var retry = buttons.FirstOrDefault(b => Equals(b.Content, Call("T", "DiscordLaunchRetry")));
            bool firstFailure = !reported && Status() == "Failed" && retry != null && LaunchCount(failed, "restart") == 1 &&
                LaunchCount(failed, "client") == 0 && Descendants(dialog).OfType<TextBox>().Any(box => box.Text.Contains("VCM-DIS-03"));
            if (firstFailure)
            {
                reported = true;
                File.Delete(fail);
                if (stillStarting)
                    window.Dispatcher.BeginInvoke(new Action(() => File.WriteAllText(Path.Combine(failed.Root, "release-restart"), "")),
                        DispatcherPriority.ApplicationIdle);
                Set("discordLaunchTimeout", TimeSpan.FromSeconds(6));
            }
            else unexpected = String.Join(" ", Descendants(dialog).OfType<TextBox>().Select(box => box.Text));
            (firstFailure ? retry : buttons.Single(b => b.IsCancel)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        click.Start();
        try
        {
            Func<Task> apply = () => (Task)Call("ChangeInstallation", failed.Edition, false, true, true);
            var task = stillStarting ? (Task)Call("RunDiscordStep", true, failed.Edition) : (Task)Call("InApplyWorkflow", apply);
            var elapsed = Stopwatch.StartNew();
            while ((!task.IsCompleted || !reported || Status() != "Done") && elapsed.Elapsed < TimeSpan.FromSeconds(8)) Pump(30);
            WaitDiscord(task);
            while (reported && Status() == "Done" && LaunchCount(failed, "client") == 0 && elapsed.Elapsed < TimeSpan.FromSeconds(8)) Pump(30);
            int updaterCount = LaunchCount(failed, "restart"), clientCount = LaunchCount(failed, "client");
            if (!reported || Status() != "Done" || updaterCount != (stillStarting ? 1 : 2) || clientCount != 1)
                throw new Exception("Relance simulée : dialogue=" + reported + ", état=" + Status() +
                    ", Update.exe=" + updaterCount + ", clients=" + clientCount + ", en cours=" + stillStarting + " " + unexpected);
            Require(reported && Status() == "Done" && Running(failed) &&
                LaunchCount(failed, "restart") == (stillStarting ? 1 : 2) && LaunchCount(failed, "client") == 1,
                stillStarting ? "Réessayer pendant que Update.exe tourne : 1 seul lancement et 1 client au total." :
                "Relance échouée : 1 tentative et 0 client avant Réessayer, puis 1 seule nouvelle tentative.");
            if (!stillStarting)
                Require(LaunchCount(failed, "installer") == 1 && File.Exists(Path.Combine(failed.Resources, "_app.asar")),
                    "Après Appliquer, Réessayer ouvre Discord sans relancer l’installateur Vencord.");
        }
        finally { click.Stop(); StopFixture(failed); }
    }

    private static int LaunchCount(EditionFixture fixture, string kind)
    {
        string log = Path.Combine(fixture.Root, kind + "-launches.txt");
        if (!File.Exists(log)) return 0;
        using (var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(stream))
            return reader.ReadToEnd().Count(character => character == '\n');
    }

    private static void WaitForClientLog(EditionFixture fixture)
    {
        var elapsed = Stopwatch.StartNew();
        while (LaunchCount(fixture, "client") == 0 && elapsed.Elapsed < TimeSpan.FromSeconds(2)) Pump(30);
    }

    private static void WaitDiscord(Task task)
    {
        var elapsed = Stopwatch.StartNew();
        while (!task.IsCompleted && elapsed.Elapsed < TimeSpan.FromSeconds(16)) Pump(30);
        if (!task.IsCompleted) throw new TimeoutException("Délai du scénario Discord dépassé.");
        task.GetAwaiter().GetResult();
    }
}
