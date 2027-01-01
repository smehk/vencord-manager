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
        await FinishWorkspaceSetup(rebuild);
    }

    private async Task FinishWorkspaceSetup(bool rebuild)
    {
        StartSetupStep(3);
        await VerifyPinnedPnpm(rebuild);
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

    private sealed class PnpmSetupIssue : InvalidOperationException
    {
        public readonly string Repository, Version;
        public readonly bool Rebuild;
        public PnpmSetupIssue(string repository, string version, bool rebuild, string message, Exception cause)
            : base(message, cause)
        {
            Repository = repository;
            Version = version;
            Rebuild = rebuild;
        }
    }

    private async Task VerifyPinnedPnpm(bool rebuild)
    {
        if (String.IsNullOrEmpty(pnpmPin)) return;
        CommandResult result = null;
        Exception failure = null;
        try { result = await Tool("pnpm", new[] { "--version" }, false, repo); }
        catch (InvalidOperationException error) { failure = error; }
        if (failure == null && result.Code == 0 && String.Equals(result.Output.Trim(), pnpmPin, StringComparison.Ordinal)) return;
        if (failure == null) failure = new CommandException(T("PnpmCheckFailed"), result, "pnpm --version");
        throw new PnpmSetupIssue(repo, pnpmPin, rebuild, String.Format(T("PnpmSetupVersion"), pnpmPin), failure);
    }

    private async Task RepairSetupPnpm(PnpmSetupIssue problem)
    {
        ReadRepoMetadata();
        NeedRepo();
        if (!repoGit || !String.Equals(repo, problem.Repository, StringComparison.OrdinalIgnoreCase) || pnpmPin != problem.Version)
            throw new InvalidOperationException(T("PnpmSetupChanged"));
        StartSetupStep(3);
        await InstallPnpmVersion(problem.Version);
        await FinishWorkspaceSetup(problem.Rebuild);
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
