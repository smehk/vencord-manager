using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal sealed partial class Launcher
{
    private const string OfficialRepository = "https://github.com/Vendicated/Vencord.git";
    private static readonly string[] SetupStages = { "SetupStageTools", "SetupStageRepository", "SetupStagePackages", "SetupStageBuild" };
    private int setupStep;

    private async void StartFirstSetup(object sender, EventArgs args)
    {
        window.ContentRendered -= StartFirstSetup;
        if (!firstSetupCompleted) await RunFullSetup();
    }

    private Task RunFullSetup()
    {
        return InWorkflow(PrepareWorkspace, false);
    }

    private string SetupProgressLabel()
    {
        return String.Format(T("SetupProgress"), setupStep, T(SetupStages[setupStep - 1]));
    }

    private void UpdateSetupControls()
    {
        View<Button>("FullSetup").IsEnabled = !busy;
        View<Button>("RetrySetup").Visibility = !busy && !firstSetupCompleted ? Visibility.Visible : Visibility.Collapsed;
        var progress = View<TextBlock>("SetupProgress");
        progress.Visibility = busy && setupStep != 0 ? Visibility.Visible : Visibility.Collapsed;
        if (setupStep != 0) progress.Text = SetupProgressLabel();
        View<Button>("StopCommand").Content = T(setupStep == 0 ? "StopCommand" : "GoBack");
    }

    private void StartSetupStep(int number)
    {
        operation.Token.ThrowIfCancellationRequested();
        setupStep = number;
        UpdateSetupControls();
        AddLine(SetupProgressLabel());
    }

    private async Task PrepareWorkspace()
    {
        StartSetupStep(1);
        bool wasCompleted = firstSetupCompleted;
        firstSetupCompleted = false;
        WritePreferences();
        if (FullLocalPath(repo) == null) throw new InvalidOperationException(T("LocalDrive"));
        await EnsureTools("all", true);
        await CheckTools(false);

        StartSetupStep(2);
        ReadRepoMetadata();
        bool rebuild = !wasCompleted;
        if (!repoGit)
        {
            await CloneVencord();
            rebuild = true;
        }
        else
        {
            NeedRepo();
            await VerifyGit();
            string before = await HeadRevision();
            await UpdateRepository();
            rebuild |= !String.Equals(before, await HeadRevision(), StringComparison.Ordinal);
        }
        RefreshWorkspace();

        StartSetupStep(3);
        await InstallDependencies();

        StartSetupStep(4);
        if (rebuild || !new[] { "patcher.js", "preload.js", "renderer.js", "renderer.css" }
            .All(name => File.Exists(Path.Combine(repo, "dist", name))))
            await BuildVencord();
        else
            AddLine(T("SetupBuildCurrent"));

        operation.Token.ThrowIfCancellationRequested();
        firstSetupCompleted = true;
        try { WritePreferences(); }
        catch { firstSetupCompleted = false; throw; }
        ReportNotice("SetupReady");
    }

    private async Task<string> HeadRevision()
    {
        var result = await Tool("git", new[] { "rev-parse", "HEAD" }, false);
        CheckResult(result);
        return result.Output.Trim();
    }

    private async Task CloneVencord()
    {
        string parent = Path.GetDirectoryName(repo);
        if (parent == null || File.Exists(repo) || (Directory.Exists(repo) && Directory.EnumerateFileSystemEntries(repo).Any()))
            throw new InvalidOperationException(T("SetupFolderOccupied"));

        SetStatus("SetupCloning");
        Directory.CreateDirectory(parent);
        string staging = Path.Combine(parent, ".vencord-setup-" + Guid.NewGuid().ToString("N"));
        try
        {
            CheckResult(await Tool("git", new[] { "clone", "--", OfficialRepository, staging }, true, parent));
            operation.Token.ThrowIfCancellationRequested();
            if (Directory.Exists(repo))
            {
                if ((File.GetAttributes(repo) & FileAttributes.ReparsePoint) != 0 || Directory.EnumerateFileSystemEntries(repo).Any())
                    throw new InvalidOperationException(T("SetupFolderOccupied"));
                Directory.Delete(repo, false);
            }
            Directory.Move(staging, repo);
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
            catch (IOException) { AddLine(T("SetupTemporaryFolder") + " " + staging); }
            catch (UnauthorizedAccessException) { AddLine(T("SetupTemporaryFolder") + " " + staging); }
        }
    }

    private static void RefreshProcessPath()
    {
        string merged = String.Join(";", new[]
        {
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Process),
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine),
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User)
        });
        Environment.SetEnvironmentVariable("Path", String.Join(";", merged.Split(';')
            .Where(entry => !String.IsNullOrWhiteSpace(entry)).Select(entry => entry.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)), EnvironmentVariableTarget.Process);
    }
}
