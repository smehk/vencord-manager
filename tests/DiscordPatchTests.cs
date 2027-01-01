using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class SmokeTests
{
    private void RunDiscordCases(Action tests)
    {
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.Show();
        try
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(window.Dispatcher));
            tests();
        }
        finally { if (window.IsLoaded) window.Close(); }
    }

    private void TestPatchRecoveryCases()
    {
        var target = MakeEdition("Stable");
        var other = MakeEdition("Canary");
        Call("RefreshEdition", other.Edition);
        Call("RefreshEdition", target.Edition);
        var list = (ListBox)window.FindName("Targets");
        list.SelectedItem = list.Items.Cast<ListBoxItem>().Single(item => item.Uid == "Canary");
        string archive = Path.Combine(target.Resources, "app.asar");
        string backup = Path.Combine(target.Resources, "_app.asar");
        string marker = Path.Combine(target.Root, "installer-ran.txt");
        byte[] original = File.ReadAllBytes(archive);
        string noChange = Path.Combine(target.Root, "installer-no-change");
        File.WriteAllText(noChange, "");
        PatchDialog(target, false, "PatchApplyAgain", true, "Detected", () => File.Delete(noChange));
        Require(PatchBadge("Stable", "Installed"), "Édition intacte après échec : le bouton réapplique Vencord à la même cible.");
        File.Delete(archive);
        File.Move(backup, archive);
        File.WriteAllText(Path.Combine(target.Root, "fail-install"), "");
        bool closedAtPrompt = false;
        Set("warnBeforeClosingDiscord", false);
        using (var running = Start(target))
        try
        {
            PatchDialog(target, false, "PatchRestore", true, "PatchIncomplete",
                () => closedAtPrompt = running.HasExited && !File.Exists(Path.Combine(target.Root, "restarted.txt")));
            Require(closedAtPrompt && Running(target), "Le client fermé pour le patch redémarre seulement après restauration.");
        }
        finally { StopFixture(target); }
        Require(File.ReadAllText(marker) == "--uninstall" && File.ReadAllBytes(archive).SequenceEqual(original) &&
            !File.Exists(backup) && PatchBadge("Stable", "Detected"),
            "Installation partielle affichée, puis retrait par le CLI vérifié et original restauré.");

        File.Delete(Path.Combine(target.Root, "fail-install"));
        Apply(target, false, false);
        Require(PatchBadge("Stable", "Installed"), "L’application complète affiche Vencord installé.");
        File.WriteAllText(Path.Combine(target.Root, "fail-uninstall"), "");
        PatchDialog(target, true, "PatchRestore", true);
        Require(File.ReadAllBytes(archive).SequenceEqual(original) && !File.Exists(backup) && PatchBadge("Stable", "Detected"),
            "Retrait partiel affiché, puis original vérifié et remis en place sans écrasement.");

        File.Delete(marker);
        File.Move(archive, backup);
        File.WriteAllText(archive, "fichier inconnu");
        PatchDialog(target, true, "PatchDownloadDiscord", false);
        Require(!File.Exists(marker) && File.ReadAllText(archive) == "fichier inconnu" && File.ReadAllBytes(backup).SequenceEqual(original),
            "Un fichier inconnu est préservé et seule la réparation Discord est proposée.");
        string tmp = archive + ".tmp";
        File.WriteAllBytes(archive, FixtureAsar.Shim(Path.Combine(root, "repo", "dist", "patcher.js")));
        File.WriteAllText(tmp, "fichier tiers");
        PatchDialog(target, true, "PatchDownloadDiscord", false);
        Require(!File.Exists(marker) && File.ReadAllText(tmp) == "fichier tiers",
            "Un fichier temporaire tiers bloque le retrait et reste intact.");
        File.Delete(tmp);
        File.Delete(backup);
        PatchDialog(target, true, "PatchDownloadDiscord", false);
        Require(!File.Exists(marker) && PatchBadge("Stable", "PatchIncomplete"),
            "Original manquant avec shim présent : édition incomplète, aucun lancement du CLI.");

        File.WriteAllBytes(archive, original);
        File.WriteAllText(Path.Combine(target.Root, "fail-install"), "");
        PatchDialog(target, false, "PatchRestore", true, "PatchIncomplete",
            () => File.AppendAllText(backup, "modifié"), "PatchDownloadDiscord");
        Require(File.ReadAllText(marker) == "--install" && File.ReadAllBytes(backup).Length > original.Length,
            "Sauvegarde changée avant le clic : retrait bloqué, sauvegarde conservée.");

        string next = Path.Combine(target.Root, "app-2.0.0");
        string resources = Directory.CreateDirectory(Path.Combine(next, "resources")).FullName;
        File.Copy(target.Executable, Path.Combine(next, Path.GetFileName(target.Executable)));
        string nextArchive = Path.Combine(resources, "app.asar");
        File.WriteAllBytes(nextArchive, original);
        bool versionBlocked = false;
        try { Call("ValidateEdition", target.Edition); }
        catch (System.Reflection.TargetInvocationException error)
        { versionBlocked = error.InnerException.Message == (string)Call("T", "PatchVersionChanged"); }
        Require(versionBlocked && File.ReadAllBytes(nextArchive).SequenceEqual(original),
            "Version Discord changée : l’action sur l’ancienne cible est refusée.");
        Require(File.ReadAllBytes(Path.Combine(other.Resources, "app.asar")).SequenceEqual(original) &&
            Directory.GetFileSystemEntries(other.Resources).Length == 1 && !File.Exists(Path.Combine(other.Root, "installer-ran.txt")) &&
            !File.Exists(Path.Combine(other.Root, "restarted.txt")) && PatchBadge("Canary", "Detected"),
            "L’autre édition simulée reste intacte pendant les deux récupérations.");
    }

    private bool PatchBadge(string edition, string key)
    {
        var row = ((ListBox)window.FindName("Targets")).Items.Cast<ListBoxItem>().Single(item => item.Uid == edition);
        return Descendants((Grid)row.Content).OfType<TextBlock>().Any(label => label.Text == (string)Call("T", key));
    }

    private void PatchDialog(EditionFixture target, bool remove, string action, bool accept, string badge = "PatchIncomplete",
        Action beforeClick = null, string followUp = null)
    {
        int dialogs = 0;
        bool expected = true;
        var click = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        click.Tick += (s, e) =>
        {
            var dialog = OpenDialog();
            if (dialog == null || !dialog.IsLoaded) return;
            var buttons = Descendants(dialog).OfType<Button>().ToArray();
            var primary = buttons.FirstOrDefault(b => b.Uid == "Primary");
            string key = dialogs == 0 ? action : followUp;
            expected &= key != null && primary != null && Equals(primary.Content, Call("T", key)) &&
                PatchBadge("Stable", badge) && Descendants(dialog).OfType<TextBox>().Any(b => b.Text.Contains("VCM-DIS-02"));
            dialogs++;
            if (dialogs == 1 && expected && beforeClick != null) beforeClick();
            (dialogs == 1 && expected && accept ? primary : buttons.Single(b => b.IsCancel)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        click.Start();
        try
        {
            Func<Task> run = () => (Task)Call("ChangeInstallation", target.Edition, remove, false, true);
            var task = (Task)Call("InWorkflow", run, true);
            var time = Stopwatch.StartNew();
            while ((!task.IsCompleted || dialogs < (followUp == null ? 1 : 2) || (bool)launcherType.GetField("busy", Members).GetValue(launcher)) &&
                time.Elapsed < TimeSpan.FromSeconds(12)) Pump(30);
            task.GetAwaiter().GetResult();
            if (!expected || time.Elapsed >= TimeSpan.FromSeconds(12))
                throw new Exception("État ou action de récupération inattendus : " + action + " / " + Status());
        }
        finally { click.Stop(); }
    }
}
