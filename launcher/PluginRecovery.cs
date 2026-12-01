using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

// One broken plugin stops the whole build: name it, and let the user set it aside without losing its files.
internal sealed partial class Launcher
{
    private async Task BuildWithRecovery()
    {
        string root = Path.Combine(repo, "src", "userplugins");
        OfferToRemoveMisplaced(root);
        while (true)
        {
            SetStatus("Building");
            var result = await Tool("pnpm", new[] { "build" }, true);
            if (result.Code == 0) return;
            operation.Token.ThrowIfCancellationRequested();
            var broken = BrokenPlugins(result.Output + "\n" + result.Error, root);
            if (broken.Length == 0) CheckResult(result);
            string names = String.Join(", ", broken);
            if (Ask(String.Format(T("PluginBroken"), names) + "\n\n" + T("PluginBrokenInfo"), "PluginSetAside", null, "GoBack") != "PluginSetAside")
                throw new CommandException(String.Format(T("PluginBroken"), names), result, lastCommand);
            // Each pass removes at least one plugin from the build, so this always ends.
            foreach (string name in broken) MovePlugin(Path.Combine(root, name), Path.Combine(root, DisabledPrefix + name));
            AddLine(String.Format(T("PluginSetAsideDone"), names));
            RefreshPlugins();
        }
    }

    private void OfferToRemoveMisplaced(string root)
    {
        var items = MisplacedItems(root);
        if (items.Length == 0) return;
        string names = String.Join(", ", items.Take(6)) + (items.Length > 6 ? "…" : "");
        string title = String.Format(T("MisplacedTitle"), names);
        string choice = Ask(title + "\n\n" + T("MisplacedInfo"), "MisplacedRemove", "MisplacedTry", "GoBack");
        if (choice == "MisplacedTry") return;
        if (choice != "MisplacedRemove") throw new OperationCanceledException();
        // Git and Vencord both ignore this folder. It is on the same drive, so nothing needs to be copied.
        string kept = Path.Combine(root, ".fichiers-retires", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(kept);
        foreach (string name in items) MovePlugin(Path.Combine(root, name), Path.Combine(kept, name));
        AddLine(T("MisplacedMoved") + " " + kept);
        RefreshPlugins();
    }

    // Only what really breaks the build of Vencord, checked with real builds. A lone index.ts or .css file is harmless.
    private static string[] MisplacedItems(string root)
    {
        if (!Directory.Exists(root)) return new string[0];
        try
        {
            return Directory.GetFileSystemEntries(root).Where(path =>
            {
                string name = Path.GetFileName(path), extension = Path.GetExtension(path).ToLowerInvariant();
                if (name.StartsWith(".") || name.StartsWith("_") || name.Equals("index.ts", StringComparison.OrdinalIgnoreCase)) return false;
                if (Directory.Exists(path))
                    return !PluginIndexNames.Concat(new[] { "package.json" }).Any(file => File.Exists(Path.Combine(path, file)));
                if (extension == ".css" || extension == ".json") return false;
                if (Path.GetFileNameWithoutExtension(name).Equals("index", StringComparison.OrdinalIgnoreCase)) return true;
                return !new[] { ".ts", ".tsx", ".js", ".jsx" }.Contains(extension) || DefinedPluginName(path) == null;
            }).Select(Path.GetFileName).ToArray();
        }
        // The check is only a help: the build still reports what it cannot read.
        catch (IOException) { return new string[0]; }
        catch (UnauthorizedAccessException) { return new string[0]; }
    }

    // Reads only the location of esbuild errors: warnings do not stop the build.
    private static string[] BrokenPlugins(string output, string root)
    {
        output = Regex.Replace(output, @"\x1B\[[0-9;]*[A-Za-z]", "");
        return Regex.Matches(output, @"\[ERROR\][^\r\n]*\s+src[\\/]userplugins[\\/]([^\\/\r\n]+?)(?:[\\/][^\r\n]*)?:\d+:\d+:").Cast<Match>()
            .Select(match => match.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase)
            // Shared files such as _authors.ts are used by other plugins.
            .Where(name => !name.StartsWith("_") && !name.StartsWith("."))
            .Where(name => Directory.Exists(Path.Combine(root, name)) || File.Exists(Path.Combine(root, name)))
            .ToArray();
    }

    private static void MovePlugin(string source, string destination)
    {
        if (Directory.Exists(source)) Directory.Move(source, destination);
        else File.Move(source, destination);
    }

    private Button ReactivateButton(string entry)
    {
        var button = new Button { Content = T("PluginReactivate"), Style = (Style)window.Resources["Compact"],
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
        button.Click += (s, e) => ReactivatePlugin(entry);
        ObserveControl(button);
        return button;
    }

    private void ReactivatePlugin(string entry)
    {
        if (busy || readingPlugins) return;
        string name = Path.GetFileName(entry).Substring(DisabledPrefix.Length);
        string destination = Path.Combine(Path.GetDirectoryName(entry), name);
        if (Directory.Exists(destination) || File.Exists(destination)) { ReportNotice("PluginIssueExists", name); return; }
        var exclusive = AcquireOperationLock();
        if (exclusive == null) return;
        Exception failure = null;
        using (exclusive)
        {
            try
            {
                MovePlugin(entry, destination);
                ReportNotice("PluginReactivated");
            }
            catch (IOException error) { failure = error; }
            catch (UnauthorizedAccessException error) { failure = error; }
        }
        RefreshPlugins();
        if (failure == null) return;
        ReportNotice("ActionRetry", failure.Message);
        var help = ExplainError(failure);
        if (ShowErrorHelp(help, ErrorReport(failure, help, T("PluginReactivate")))) ReactivatePlugin(entry);
    }

    // Accepts the folder just above Vencord or one inside it: both are easy mistakes to make.
    private static string FindVencordFolder(string selected)
    {
        if (IsVencordFolder(selected)) return selected;
        string child = Path.Combine(selected, "Vencord");
        if (IsVencordFolder(child)) return child;
        for (string parent = Path.GetDirectoryName(selected); parent != null; parent = Path.GetDirectoryName(parent))
            if (IsVencordFolder(parent)) return parent;
        return null;
    }

    private static bool IsVencordFolder(string path)
    {
        return File.Exists(Path.Combine(path, "package.json")) && Directory.Exists(Path.Combine(path, "src", "plugins"));
    }

    private static bool IsEmptyFolder(string path)
    {
        try { return !Directory.EnumerateFileSystemEntries(path).Any(); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
