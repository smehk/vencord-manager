using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

internal sealed partial class Launcher
{
    private bool importingPlugins;

    private void InitializePluginImport()
    {
        var view = View<DockPanel>("PluginsView");
        view.PreviewDragOver += (sender, e) =>
        {
            e.Effects = !busy && e.Data.GetDataPresent(DataFormats.FileDrop)
                ? e.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        view.PreviewDrop += async (sender, e) =>
        {
            e.Handled = true;
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (!busy && paths != null) await ImportPlugins(paths);
        };
        View<Button>("ImportPlugin").Click += async (sender, e) => await BrowsePlugins();
    }

    private async Task BrowsePlugins()
    {
        var picker = new OpenFileDialog
        {
            Title = T("PluginImportFiles"),
            Filter = T("PluginImportFiles") + "|*.ts;*.tsx;*.js;*.jsx",
            CheckFileExists = true
        };
        if (picker.ShowDialog(window) == true) await ImportPlugins(picker.FileNames);
    }

    private async Task ImportPlugins(string[] paths)
    {
        if (busy || paths.Length == 0) return;
        if (!HasPackage() || !Directory.Exists(Path.Combine(repo, "src"))) { ReportNotice("MissingRepo"); return; }

        string root = Path.Combine(repo, "src", "userplugins");
        string names = String.Join(", ", paths.Take(6).Select(Path.GetFileName));
        if (paths.Length > 6) names += "…";
        if (!Confirm(String.Format(T("PluginImportConfirm"), paths.Length, names, root))) return;
        if (busy) return;
        var exclusive = AcquireOperationLock();
        if (exclusive == null) return;

        busy = installerWriting = importingPlugins = true;
        UpdateControls();
        ReportNotice("PluginImportRunning");
        int copied = 0;
        string failed = null;
        using (exclusive)
        {
            foreach (string path in paths)
            {
                try
                {
                    await Task.Run(() => CopyPlugin(path, root));
                    copied++;
                }
                catch (Exception error)
                {
                    if (!(error is IOException || error is UnauthorizedAccessException || error is ArgumentException ||
                        error is NotSupportedException || error is System.Security.SecurityException)) throw;
                    failed = Path.GetFileName(path);
                    break;
                }
            }
        }
        busy = installerWriting = importingPlugins = false;
        UpdateControls();
        RefreshPlugins();
        ReportNotice(failed == null ? "PluginImportDone" : "PluginImportFailed",
            (failed == null ? "" : failed + " · ") + copied + "/" + paths.Length);
        if (closeAfterTask) QueueClose();
    }

    private static void CopyPlugin(string path, string root)
    {
        string source = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(source);
        bool folder = Directory.Exists(source);
        string entryFile = folder
            ? new[] { "index.ts", "index.tsx", "index.js", "index.jsx" }.Select(entry => Path.Combine(source, entry)).FirstOrDefault(File.Exists)
            : source;
        if (String.IsNullOrEmpty(name) || name.StartsWith(".") || name.StartsWith("_") ||
            name.Equals("index.ts", StringComparison.OrdinalIgnoreCase) ||
            root.Equals(source, StringComparison.OrdinalIgnoreCase) ||
            root.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            entryFile == null || (!folder && !Regex.IsMatch(name, @"(?<!\.d)\.(?:tsx?|jsx?)$", RegexOptions.IgnoreCase)))
            throw new IOException();

        using (var reader = new StreamReader(entryFile, true))
        {
            var buffer = new char[128 * 1024];
            int read = reader.ReadBlock(buffer, 0, buffer.Length);
            if (!Regex.IsMatch(new string(buffer, 0, read), @"\bdefinePlugin\s*\(\s*\{")) throw new IOException();
        }

        Directory.CreateDirectory(root);
        string destination = Path.Combine(root, name);
        string archived = Path.Combine(root, DisabledPrefix + name);
        if (File.Exists(destination) || Directory.Exists(destination) || File.Exists(archived) || Directory.Exists(archived))
            throw new IOException();

        // Stage outside the plugin inventory and publish only a complete copy.
        string staging = Path.Combine(Path.GetDirectoryName(root), ".vcm-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        string temporary = Path.Combine(staging, name);
        try
        {
            CopyPluginItem(source, temporary);
            if (folder) Directory.Move(temporary, destination);
            else File.Move(temporary, destination);
        }
        finally
        {
            Directory.Delete(staging, true);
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
