using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class Launcher
{
    private bool importingPlugins, dropFolderShown, receivingDrop, readingPlugins;
    private CancellationTokenSource importReadCancellation;
    private readonly FolderArt dropFolder = new FolderArt();
    private readonly DispatcherTimer dropLeave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };

    private void InitializePluginImport()
    {
        window.Closed += (s, e) => { if (importReadCancellation != null) importReadCancellation.Cancel(); };
        View<ContentControl>("DropFolder").Content = dropFolder;
        var surface = View<Grid>("Root");
        surface.AllowDrop = true;
        DragEventHandler over = (sender, e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effects = CanReceiveDrop() ? e.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            if (e.Effects != DragDropEffects.None) ShowDropFolder();
        };
        surface.PreviewDragEnter += over;
        surface.PreviewDragOver += over;
        // Text can still be dropped into the text fields, which handle it first.
        surface.DragOver += (sender, e) => { e.Effects = DragDropEffects.None; e.Handled = true; };
        // Crossing from one control to another also raises DragLeave: only a pause means the file left the window.
        surface.PreviewDragLeave += (sender, e) => { if (dropFolderShown) { dropLeave.Stop(); dropLeave.Start(); } };
        dropLeave.Tick += (sender, e) => HideDropFolder();
        surface.PreviewDrop += (sender, e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Handled = true;
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (!CanReceiveDrop() || paths == null || paths.Length == 0)
            {
                e.Effects = DragDropEffects.None;
                HideDropFolder();
                return;
            }
            e.Effects = e.AllowedEffects & DragDropEffects.Copy;
            // Explorer keeps its drag cursor until this handler returns, so the question is asked afterwards.
            receivingDrop = true;
            dropLeave.Stop();
            window.Dispatcher.BeginInvoke(new Action(async () => await ReceiveDrop(paths)), DispatcherPriority.Background);
        };
        View<Button>("ImportPlugin").Click += async (sender, e) => await BrowsePlugins();
        var search = View<TextBox>("PluginSearch");
        search.TextChanged += (sender, e) => RenderPlugins();
        search.PreviewKeyDown += (sender, e) =>
        {
            // The first Escape clears the search, the next one leaves the page as usual.
            if (e.Key != System.Windows.Input.Key.Escape || search.Text.Length == 0) return;
            search.Clear();
            e.Handled = true;
        };
    }

    private bool CanReceiveDrop()
    {
        return !busy && !receivingDrop && !readingPlugins && openDialogs == 0 && !UpdatePageOpen;
    }

    private void ShowDropFolder()
    {
        dropLeave.Stop();
        if (dropFolderShown) return;
        dropFolderShown = true;
        View<TextBlock>("DropTitle").Text = T("DropTitle");
        FadeLayer("DropOverlay", true, QuickMotion);
        dropFolder.Animate(true);
    }

    private void HideDropFolder()
    {
        dropLeave.Stop();
        if (!dropFolderShown) return;
        dropFolderShown = false;
        dropFolder.Animate(false);
        FadeLayer("DropOverlay", false, FolderArt.Duration);
    }

    private async Task ReceiveDrop(string[] paths)
    {
        try
        {
            window.Activate();
            if (dropFolderShown)
            {
                // Let the folder close on its new content before it fades.
                dropFolder.Animate(false);
                if (SystemParameters.ClientAreaAnimation) await Task.Delay(FolderArt.Duration + 160);
                dropFolderShown = false;
                FadeLayer("DropOverlay", false, QuickMotion);
            }
        }
        finally { receivingDrop = false; }
        if (busy) return;
        Navigate("Plugins");
        await ImportPlugins(paths);
        ShowUpdateWhenIdle();
    }

    private async Task BrowsePlugins()
    {
        if (!CanReceiveDrop()) return;
        string folder;
        openDialogs++;
        try
        {
            folder = FolderPicker.Show(new System.Windows.Interop.WindowInteropHelper(window).Handle, T("PluginPickFolder"), T("PluginImportAdd"));
        }
        finally { openDialogs--; }
        if (folder != null) await ImportPlugins(new[] { folder });
        ShowUpdateWhenIdle();
    }

    private async Task ImportPlugins(string[] paths)
    {
        if (busy || readingPlugins || paths.Length == 0) return;
        if (!HasPackage() || !Directory.Exists(Path.Combine(repo, "src"))) { ReportNotice("MissingRepo"); return; }

        string root = Path.Combine(repo, "src", "userplugins");
        // Archives are opened here, outside Vencord, until the user has confirmed.
        string workspace = Path.Combine(Path.GetTempPath(), "vcm-import-" + Guid.NewGuid().ToString("N"));
        try
        {
            PluginSelection selection;
            importReadCancellation = new CancellationTokenSource();
            var token = importReadCancellation.Token;
            readingPlugins = true;
            UpdateControls();
            ShowImportNotice("PluginImportReading");
            try
            {
                selection = await Task.Run(() =>
                {
                    Directory.CreateDirectory(workspace);
                    return InspectPlugins(paths, root, workspace, token);
                });
            }
            catch (OperationCanceledException)
            {
                ShowImportNotice("Canceled");
                return;
            }
            catch (Exception error)
            {
                if (!IsFileError(error)) throw;
                ReportNotice("PluginImportFailed", error.Message);
                return;
            }
            finally
            {
                readingPlugins = false;
                importReadCancellation.Dispose();
                importReadCancellation = null;
                UpdateControls();
            }
            ShowImportNotice(null);
            if (selection.Plugins.Count == 0) ShowImportIssues(selection);
            else if (ConfirmImport(selection)) await CopyPlugins(selection);
        }
        finally
        {
            var cleanup = Task.Run(() => DeleteImportFolder(workspace));
        }
    }

    private void ShowImportNotice(string key)
    {
        noticeKey = key;
        noticeDetail = null;
        UpdateNotice();
    }

    private static void DeleteImportFolder(string folder)
    {
        // Anything still locked is removed by RemoveStaleFolders at a later launch.
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private async Task CopyPlugins(PluginSelection selection)
    {
        while (true)
        {
            var error = await CopyRemainingPlugins(selection);
            if (error == null || closeAfterTask) return;
            // A line of text is easy to miss: say why the copy stopped and what to do.
            var help = ExplainError(error);
            if (!ShowErrorHelp(help, ErrorReport(error, help, T("PluginImportRunning")))) return;
        }
    }

    // Returns what stopped the copy. The plugins already copied leave the selection, so trying again only copies the others.
    private async Task<Exception> CopyRemainingPlugins(PluginSelection selection)
    {
        if (busy) return null;
        var exclusive = AcquireOperationLock();
        if (exclusive == null) return null;

        busy = installerWriting = importingPlugins = true;
        UpdateControls();
        ReportNotice("PluginImportRunning");
        int total = selection.Plugins.Count, copied = 0;
        string failed = null;
        Exception failure = null;
        try
        {
            using (exclusive)
            {
                foreach (var plugin in selection.Plugins.ToArray())
                {
                    var current = plugin;
                    try
                    {
                        await Task.Run(() => CopyPlugin(current, selection.Root));
                        copied++;
                        selection.Plugins.Remove(current);
                    }
                    catch (Exception error)
                    {
                        if (!IsFileError(error)) throw;
                        failed = current.Name;
                        failure = error;
                        break;
                    }
                }
            }
        }
        finally
        {
            busy = installerWriting = importingPlugins = false;
            UpdateControls();
        }
        if (copied != 0) View<TextBox>("PluginSearch").Clear();
        RefreshPlugins();
        ReportNotice(failed == null ? "PluginImportDone" : "PluginImportFailed",
            (failed == null ? "" : failed + " · ") + copied + "/" + total);
        if (closeAfterTask) QueueClose();
        return failure;
    }

    private static void CopyPlugin(PluginCandidate plugin, string root)
    {
        Directory.CreateDirectory(root);
        if (PluginExists(root, plugin.Name)) throw new IOException();
        string destination = Path.Combine(root, plugin.Name);

        // Stage outside the plugin inventory and publish only a complete copy.
        string staging = Path.Combine(Path.GetDirectoryName(root), ".vcm-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        string temporary = Path.Combine(staging, plugin.Name);
        try
        {
            CopyPluginItem(plugin.Source, temporary);
            if (Directory.Exists(temporary)) Directory.Move(temporary, destination);
            else File.Move(temporary, destination);
        }
        finally
        {
            // A leftover empty folder must not turn a finished copy into a failure, nor hide the real error.
            DeleteImportFolder(staging);
        }
    }

    private static void CopyPluginItem(string source, string destination)
    {
        var attributes = File.GetAttributes(source);
        if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
        if ((attributes & FileAttributes.Directory) == 0)
        {
            File.Copy(source, destination);
            // The original source may be marked read-only.
            File.SetAttributes(destination, FileAttributes.Normal);
            return;
        }
        Directory.CreateDirectory(destination);
        foreach (string child in Directory.EnumerateFileSystemEntries(source))
        {
            string name = Path.GetFileName(child);
            if (name == ".git" || name == "node_modules") continue;
            CopyPluginItem(child, Path.Combine(destination, name));
        }
    }
}
