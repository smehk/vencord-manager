using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

internal sealed partial class SmokeTests
{
    private void TestAuditCases()
    {
        TestCommandDiagnostics();
        TestTarQuota();
        TestPinnedSetup();
        TestReadableDetails();
        TestNativeMotion();
    }

    private void TestCommandDiagnostics()
    {
        string pidFile = Path.Combine(root, "pipe-child.txt");
        using (var operation = new CancellationTokenSource())
        {
            Set("operation", operation);
            Set("lastCommand", "❯ test diagnostic");
            var info = (ProcessStartInfo)Call("CommandInfo", stub, "--error-with-child \"" + pidFile + "\"", root);
            var elapsed = Stopwatch.StartNew();
            Exception failure = null;
            try { WaitDiscord((Task)Call("RunProcess", info, false, true)); }
            catch (InvalidOperationException error) { failure = error; }
            finally
            {
                Set("operation", null);
                if (File.Exists(pidFile))
                    try
                    {
                        using (var child = Process.GetProcessById(Int32.Parse(File.ReadAllText(pidFile))))
                            if (!child.HasExited && String.Equals(child.MainModule.FileName, stub, StringComparison.OrdinalIgnoreCase))
                            { child.Kill(); child.WaitForExit(2000); }
                    }
                    catch (ArgumentException) { }
            }
            string report = failure == null ? "" : (string)Call("ErrorReport", failure, Explain(failure), "Test");
            Require(report.Contains("VCM_TEST_ERREUR_PETIT_ENFANT") && report.Contains("VCM_TEST_STDOUT_AVANT_TIMEOUT") &&
                report.Contains((string)Call("T", "LingeringProcess")) && elapsed.ElapsedMilliseconds >= 1300 && elapsed.ElapsedMilliseconds < 5500,
                "Flux hérité : stdout, stderr et avertissement figurent dans le rapport en moins de 5,5 s.");
        }
    }

    private void TestTarQuota()
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, "quota")).FullName;
        string content = Path.Combine(folder, "content");
        string seven = Path.Combine(folder, "échantillon.7z");
        string rar = Path.Combine(folder, "échantillon.rar");
        File.WriteAllBytes(rar, Convert.FromBase64String(RarArchive));
        File.WriteAllBytes(Path.Combine(folder, "first.bin"), new byte[16]);
        File.WriteAllBytes(Path.Combine(folder, "second.bin"), new byte[4096]);
        using (var tar = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"),
            "-a -cf \"échantillon.7z\" first.bin second.bin") { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true }))
            if (!tar.WaitForExit(5000) || tar.ExitCode != 0) throw new Exception("Impossible de créer le 7z simulé.");

        Directory.CreateDirectory(content);
        Require(Call("ExtractWithWindows", rar, folder, content, CancellationToken.None, 4096L, null) == null &&
            new FileInfo(Path.Combine(content, "RarPlug", "index.ts")).Length == 49, "RAR valide : 49 octets extraits.");
        Directory.Delete(content, true);
        Directory.CreateDirectory(content);
        Require(Call("ExtractWithWindows", seven, folder, content, CancellationToken.None, 8192L, null) == null &&
            Directory.GetFiles(content).Sum(file => new FileInfo(file).Length) == 4112, "7z valide : 4 112 octets extraits.");
        Directory.Delete(content, true);

        string longName = new string('é', 72) + ".ts";
        File.WriteAllText(Path.Combine(folder, longName), "ok");
        string longArchive = Path.Combine(folder, "long.7z");
        using (var tar = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"),
            "-a -cf long.7z \"" + longName + "\"") { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true }))
            if (!tar.WaitForExit(5000) || tar.ExitCode != 0) throw new Exception("Impossible de créer le 7z avec un nom long.");
        Directory.CreateDirectory(content);
        Require(Call("ExtractWithWindows", longArchive, folder, content, CancellationToken.None, 32L, null) == null &&
            File.ReadAllText(Path.Combine(content, longName)) == "ok", "7z valide : nom Unicode de plus de 100 octets conservé.");
        Directory.Delete(content, true);

        foreach (bool cancel in new[] { false, true })
        using (var source = new CancellationTokenSource())
        {
            Directory.CreateDirectory(content);
            long bytes = 0;
            Action<long> measure = reported =>
            {
                bytes = Directory.GetFiles(content).Sum(file => new FileInfo(file).Length);
                if (bytes != reported) throw new Exception("Mesure disque incohérente.");
                if (cancel) source.Cancel();
            };
            object issue;
            try { issue = Call("ExtractWithWindows", seven, folder, content, source.Token, cancel ? 8192L : 32L, measure); }
            catch (TargetInvocationException error)
            {
                if (!cancel || !(error.InnerException is OperationCanceledException)) throw;
                issue = "annulé";
            }
            Require(Equals(issue, cancel ? "annulé" : "PluginIssueTooBig") && bytes == 16 && !Directory.Exists(content),
                cancel ? "Annulation 7z : 16 octets mesurés sur disque, dossier supprimé." :
                "Quota 7z de 32 octets : 16 octets mesurés sur disque, dépassement refusé et dossier supprimé.");
        }
        string invalid = Path.Combine(folder, "abîmé.rar");
        File.WriteAllText(invalid, "pas une archive");
        Directory.CreateDirectory(content);
        Require(Equals(Call("ExtractArchive", invalid, ".rar", folder, content, CancellationToken.None), "PluginIssueArchive") &&
            !Directory.Exists(content), "RAR illisible : erreur signalée, dossier temporaire supprimé.");
    }

    private void TestPinnedSetup()
    {
        string tools = Directory.CreateDirectory(Path.Combine(root, "audit-tools")).FullName;
        foreach (string name in new[] { "git", "node", "pnpm", "npm" }) File.Copy(stub, Path.Combine(tools, name + ".exe"));
        string oldPath = Environment.GetEnvironmentVariable("PATH");
        string clone = Path.Combine(root, "nouveau-vencord");
        Set("repo", clone);
        Set("firstSetupCompleted", false);
        Set("repoValid", false);
        bool offered = false;
        var click = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        click.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            var buttons = Descendants(dialog).OfType<Button>().ToArray();
            var repair = buttons.FirstOrDefault(button => Equals(button.Content, Call("T", "PnpmSetupRepair")));
            var report = Descendants(dialog).OfType<TextBox>().SingleOrDefault();
            offered = !offered && repair != null && report != null && report.Text.Contains("VCM-PNP-08") &&
                report.Text.Contains("10.11.0") && report.Text.Contains("10.9.0") && File.Exists(Path.Combine(clone, "checkout.txt"));
            (offered ? repair : buttons.Single(button => button.IsCancel)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        Environment.SetEnvironmentVariable("PATH", tools + ";" + oldPath);
        click.Start();
        try
        {
            foreach (string name in new[] { "git", "node", "pnpm", "npm" })
                if (!Equals(Call("FindTool", name), Path.Combine(tools, name + ".exe"))) throw new Exception("Outil simulé introuvable : " + name);
            var task = (Task)Call("RunFullSetup");
            var elapsed = Stopwatch.StartNew();
            while ((!offered || Status() != "Done" || !task.IsCompleted) && elapsed.ElapsedMilliseconds < 12000) Pump(30);
            WaitDiscord(task);
            Require(offered && Status() == "Done" && File.ReadAllText(Path.Combine(root, "pnpm-réparé.txt")) == "pnpm@10.11.0",
                "pnpm différent dans le dépôt : erreur VCM-PNP-08 et réparation limitée à pnpm@10.11.0.");
            Require(File.ReadAllLines(Path.Combine(root, "git-setup.log")).SequenceEqual(new[] { "clone" }) &&
                File.ReadAllText(Path.Combine(clone, "checkout.txt")) == "clone conservé" &&
                File.ReadAllLines(Path.Combine(clone, "pnpm-setup.log")).SequenceEqual(new[] { "--version", "--version", "install", "build" }),
                "Reprise : 1 seul clone, contrôle pnpm dans le dépôt, installation et build terminés.");
        }
        finally { click.Stop(); Environment.SetEnvironmentVariable("PATH", oldPath); }
    }

    private void TestReadableDetails()
    {
        window.Width = 650;
        window.Height = 450;
        string path = root + "\\" + String.Join("\\", Enumerable.Repeat("chemin-très-long", 22));
        foreach (string locale in new[] { "fr", "en", "tr", "ar" })
        {
            Set("language", locale);
            Call("Translate");
            // The long string is only a display fixture. No filesystem operation is performed on it.
            foreach (string name in new[] { "RepoPath", "SettingsPath" }) ((TextBox)window.FindName(name)).Text = path;
            Call("ReportNotice", "PreferencesError", path);
            foreach (string page in new[] { "Home", "Plugins", "Settings" })
            {
                Call("Navigate", page);
                Pump(230);
                var notice = (TextBox)window.FindName(page == "Home" ? "ConsoleNotice" : page == "Plugins" ? "PluginNotice" : "SettingsNotice");
                string message = (string)Call("T", "PreferencesError") + " " + path;
                if (!TextFit.ReadableDetail(notice, message) || AutomationProperties.GetName(notice).Length == 0)
                    throw new Exception("Notice inaccessible : " + locale + "/" + page +
                        ", visible=" + notice.IsVisible + ", texte=" + (notice.Text == message) +
                        ", largeur=" + notice.ExtentWidth + "/" + notice.ViewportWidth +
                        ", caractères=" + notice.Text.Length + "/" + message.Length);
                if (page != "Plugins" && !TextFit.ReadableDetail((TextBox)window.FindName(page == "Home" ? "RepoPath" : "SettingsPath"), path))
                    throw new Exception("Chemin inaccessible : " + locale + "/" + page);
            }
            Console.WriteLine("OK  650×450 " + locale + " : chemins et notices complets après défilement.");
        }
        Call("Navigate", "Home");
        Pump(250);
        var pathBox = (TextBox)window.FindName("RepoPath");
        var copy = (Button)window.FindName("CopyPath");
        window.Activate();
        Keyboard.Focus(copy);
        if (!copy.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous))) throw new Exception("Navigation Tab indisponible.");
        ApplicationCommands.SelectAll.Execute(null, pathBox);
        Require(pathBox.IsKeyboardFocused && pathBox.SelectedText == path && pathBox.GetLineIndexFromCharacterIndex(path.Length - 1) > 0,
            "Tab inverse atteint le chemin et Ctrl+A sélectionne le texte complet.");
    }

    private void TestNativeMotion()
    {
        var systemEvent = typeof(SystemParameters).GetField("StaticPropertyChanged", BindingFlags.Static | BindingFlags.NonPublic);
        Func<int> subscriptions = () =>
        {
            var handlers = (Delegate)systemEvent.GetValue(null);
            return handlers == null ? 0 : handlers.GetInvocationList().Count(handler =>
                ReferenceEquals(handler.Target, launcher) && handler.Method.Name == "MotionPreferenceChanged");
        };
        if (subscriptions() != 1) throw new Exception("Abonnement WPF au changement de réglage absent ou dupliqué.");
        var motion = launcherType.GetField("motion", Members).GetValue(launcher);
        var play = motion.GetType().GetMethod("Play");
        var timer = (DispatcherTimer)motion.GetType().GetField("timer", Members).GetValue(motion);
        double progress = -1;
        Call("ApplyMotionPreference", true);
        play.Invoke(motion, new object[] { new object(), 1500, new Action<double>(p => progress = p), true, false });
        if (!timer.IsEnabled) throw new Exception("Animation WPF non démarrée.");
        Call("ApplyMotionPreference", false);
        if (progress != 1 || timer.IsEnabled) throw new Exception("Animation WPF encore active en mode réduit.");
        Call("ApplyMotionPreference", true);
        play.Invoke(motion, new object[] { new object(), 1500, new Action<double>(p => progress = p), true, false });
        Require(timer.IsEnabled && progress == 0, "Animations WPF réduites et réactivées à chaud, sans minuterie au repos en mode réduit.");
        window.Close();
        Require(subscriptions() == 0 && !timer.IsEnabled,
            "Fermeture : abonnement au réglage Windows retiré et minuterie arrêtée.");
    }
}
