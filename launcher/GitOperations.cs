using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal sealed partial class Launcher
{
    private string backupHintKey, backupHintId;

    private void ShowBackup(string key, string backup)
    {
        backupHintKey = key;
        backupHintId = backup;
        RefreshBackupHint();
    }

    private void RefreshBackupHint()
    {
        var label = View<System.Windows.Controls.TextBlock>("BackupHint");
        label.Text = backupHintKey == null ? "" : T(backupHintKey) + " " + backupHintId;
        label.Visibility = backupHintKey == null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }

    private async Task VerifyGit()
    {
        NeedRepo();
        var root = await Tool("git", new[] { "rev-parse", "--show-toplevel" }, false);
        if (root.Code != 0 || !String.Equals(FullLocalPath(root.Output.Trim()), FullLocalPath(repo), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(T("GitRoot"));
    }

    private async Task<string> SaveLocalChanges()
    {
        SetStatus("Stashing");
        await VerifyGit();
        var state = await Tool("git", new[] { "status", "--porcelain", "--untracked-files=normal" }, false);
        CheckResult(state);
        if (String.IsNullOrWhiteSpace(state.Output)) { AddLine(T("NoChanges")); return null; }
        if (HasMergeConflicts(state.Output)) throw new InvalidOperationException(T("ConflictsExisting"));
        string label = StashLabel + Guid.NewGuid().ToString("N");
        await RunTool("Stashing", "git", "stash", "push", "--include-untracked", "-m", label);
        string backup = await FindBackup(label);
        if (backup == null) throw new InvalidOperationException(T("BackupUnconfirmed"));
        ShowBackup("BackupSaved", backup.Substring(0, 8));
        ReportNotice("BackupSaved", backup.Substring(0, 8));
        return backup;
    }

    private async Task<string> FindBackup(string label)
    {
        var result = await Tool("git", new[] { "stash", "list", "--format=%H%x09%gs" }, false);
        CheckResult(result);
        foreach (string line in result.Output.Split('\n'))
        {
            var match = Regex.Match(line, @"^([0-9a-f]{40,64})\t.*?: (.*)\s*$");
            if (!match.Success) continue;
            string subject = match.Groups[2].Value.TrimEnd();
            if (label != null ? subject == label : subject.StartsWith(StashLabel, StringComparison.Ordinal)
                && !RestoredBefore(match.Groups[1].Value))
                return match.Groups[1].Value;
        }
        return null;
    }

    private string RestoredFile()
    {
        return Path.Combine(Path.GetDirectoryName(preferencesFile), "restored-git.txt");
    }

    private bool RestoredBefore(string hash)
    {
        string file = RestoredFile();
        return File.Exists(file) && File.ReadLines(file).Any(line => line == hash);
    }

    private async Task RestoreLatest()
    {
        await VerifyGit();
        string backup = await FindBackup(null);
        if (backup == null) { ShowBackup("NoBackup", null); ReportNotice("NoBackup"); return; }
        await RestoreBackup(backup);
    }

    private async Task RestoreBackup(string backup)
    {
        SetStatus("Restoring");
        var state = await Tool("git", new[] { "status", "--porcelain", "--untracked-files=no" }, false);
        CheckResult(state);
        if (!String.IsNullOrWhiteSpace(state.Output)) throw new InvalidOperationException(T("RestoreDirty"));
        var result = await Tool("git", new[] { "stash", "apply", "--index", backup }, true);
        if (result.Code != 0)
        {
            var files = await Tool("git", new[] { "diff", "--name-only", "--diff-filter=U" }, false);
            var list = String.Join(", ", files.Output.Split('\n').Select(line => line.Trim()).Where(line => line.Length != 0).Take(8));
            throw new InvalidOperationException(String.Format(T("RestoreConflict"), backup.Substring(0, 8)) + (list.Length == 0 ? "" : " " + list));
        }
        try
        {
            string file = RestoredFile();
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var hashes = (File.Exists(file) ? File.ReadAllLines(file) : new string[0]).Concat(new[] { backup });
            WriteAtomic(file, hashes.Distinct().ToArray());
        }
        catch (IOException) { AddLine(T("PreferencesError")); }
        catch (UnauthorizedAccessException) { AddLine(T("PreferencesError")); }
        ShowBackup("BackupRestored", backup.Substring(0, 8));
        ReportNotice("BackupRestored", backup.Substring(0, 8));
    }

    private static bool HasMergeConflicts(string state)
    {
        return Regex.IsMatch(state, @"(?m)^(DD|AU|UD|UA|DU|AA|UU) ");
    }

    private async Task SyncRemote()
    {
        await VerifyGit();
        SetStatus("Pulling");
        var tracking = await Tool("git", new[] { "rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{upstream}" }, false);
        if (tracking.Code != 0) throw new InvalidOperationException(T("NoUpstream"));
        await RunTool("Pulling", "git", "fetch");
        var merged = await Tool("git", new[] { "merge", "--ff-only", "--no-overwrite-ignore", "@{upstream}" }, true);
        if (merged.Code != 0) throw new InvalidOperationException(T("UpdateBlocked"));
        RefreshWorkspace();
    }

    private async Task UpdateRepository()
    {
        string backup = autoStash ? await SaveLocalChanges() : null;
        ExceptionDispatchInfo failure = null;
        try { await SyncRemote(); }
        catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }
        // Même après un échec, les modifications mises de côté reviennent dans le dossier.
        if (backup != null)
        {
            try { await RestoreBackup(backup); }
            catch
            {
                if (failure == null) throw;
                ReportNotice("BackupSaved", backup.Substring(0, 8));
            }
            finally { RefreshPlugins(); }
        }
        if (failure != null) failure.Throw();
    }

    private Task UpdateRepo() { return InWorkflow(UpdateRepository); }

    private Task UpdateEverything()
    {
        var target = SelectedTarget();
        if (target == null) { ReportNotice("ChooseEdition"); return Task.FromResult(0); }
        return InApplyWorkflow(async () =>
        {
            NeedRepo();
            NeedTool("git");
            NeedTool("pnpm");
            bool wasRunning = ProbeDiscord(ValidateEdition(target));
            await VerifyNode();
            await UpdateRepository();
            await InstallDependencies();
            await BuildVencord();
            await ChangeInstallation(target, false, wasRunning);
        });
    }
}
