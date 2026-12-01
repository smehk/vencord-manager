using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

internal sealed partial class Launcher
{
    private const string DisabledPrefix = ".vencord-disabled-";
    private readonly Dictionary<string, Edition> editions = new Dictionary<string, Edition>();
    private string selectedEdition, pluginInventoryNotice;
    private bool renderingTargets, hasRenderedTargets;
    private double sidebarWidth = 296;

    private sealed class Edition
    {
        public string Name;
        public string Folder;
        public string Resources;
        public string Executable;
        public bool Patched;
        public bool PatcherExists;
        public string Patcher;
    }

    private bool HasGit()
    {
        string metadata = Path.Combine(repo, ".git");
        return Directory.Exists(metadata) || File.Exists(metadata);
    }

    private bool HasPackage()
    {
        return File.Exists(Path.Combine(repo, "package.json"));
    }

    private void Navigate(string page)
    {
        string previous = currentPage;
        foreach (string name in new[] { "Home", "Plugins", "Settings" })
        {
            var button = View<Button>(name);
            button.Uid = name == page ? "ActiveRail" : "";
            AutomationProperties.SetItemStatus(button, name == page ? T("ActivePage") : "");
        }
        if (previous == page) return;
        currentPage = page;
        bool console = page == "Home";
        View<Border>("ConsoleSidebar").Visibility = console ? Visibility.Visible : Visibility.Collapsed;
        ((ColumnDefinition)window.FindName("SidebarColumn")).Width = new GridLength(console ? sidebarWidth : 0);
        if (page == "Plugins") RefreshPlugins();
        View<Grid>("ConsoleView").Visibility = page == "Home" ? Visibility.Visible : Visibility.Collapsed;
        View<DockPanel>("PluginsView").Visibility = page == "Plugins" ? Visibility.Visible : Visibility.Collapsed;
        View<DockPanel>("SettingsView").Visibility = page == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        UpdateStatus();
        AnimatePage(previous, page, View<FrameworkElement>(page == "Home" ? "ConsoleView" : page + "View"));
    }

    private void CopyText(string value, string control)
    {
        if (value.Length == 0) return;
        try
        {
            Clipboard.SetText(value);
            View<Button>(control).ToolTip = T("Copied");
        }
        catch (ExternalException) { ReportNotice("ClipboardError"); }
    }

    private void MoveHistory(int direction)
    {
        if (history.Count == 0) return;
        if (historyIndex == history.Count) commandDraft = input.Text;
        historyIndex = Math.Max(0, Math.Min(history.Count, historyIndex + direction));
        input.Text = historyIndex == history.Count ? commandDraft : history[historyIndex];
        input.CaretIndex = input.Text.Length;
    }

    private void ChangeAutoStash()
    {
        var box = View<CheckBox>("AutoStash");
        if (box.IsChecked != true && !Confirm(T("StashQuestion")))
        {
            box.IsChecked = true;
            return;
        }
        autoStash = box.IsChecked == true;
        UpdatePullLabel();
        SavePreferences();
    }

    private void UpdatePullLabel()
    {
        View<TextBlock>("PullCommand").Text = autoStash ? T("AutoBackupHint") : T("UpdateWithoutBackup");
    }

    private void BrowseRepo()
    {
        string selected;
        openDialogs++;
        try { selected = FolderPicker.Show(new System.Windows.Interop.WindowInteropHelper(window).Handle, T("FolderTitle"), T("Proceed")); }
        finally { openDialogs--; }
        if (selected != null) ChangeRepo(selected);
    }

    private void ChangeRepo(string selected)
    {
        selected = FullLocalPath(selected);
        if (selected == null) { ReportNotice("LocalDrive"); return; }
        selected = FindVencordFolder(selected) ?? selected;
        string previous = repo;
        repo = selected;
        ReadRepoMetadata();
        bool empty = IsEmptyFolder(selected);
        bool refused = !repoValid && !repoGit && !empty;
        if (refused) Ask(T("FolderWrong") + "\n\n" + T("FolderWrongInfo"), null, null, "PluginIssueClose");
        if (refused || ((!repoValid || !repoGit) && !Confirm(T(empty ? "FolderEmpty" : "FolderQuestion") + "\n\n" + selected)))
        {
            repo = previous;
            ReadRepoMetadata();
            return;
        }
        ShowBackup(null, null);
        SavePreferences();
        RefreshWorkspace();
    }

    private void RefreshWorkspace()
    {
        ReadRepoMetadata();
        FindTargets();
        RefreshWorkspaceLabels();
        RefreshPlugins();
    }

    private void RefreshWorkspaceLabels()
    {
        View<TextBlock>("RepoStatus").Text = T(repoValid && repoGit ? "RepoReady" : repoValid || repoGit ? "RepoPartial" : "RepoMissing");
        View<Ellipse>("RepoDot").SetResourceReference(Shape.FillProperty, repoValid && repoGit ? "Good" : "Muted");
        foreach (string name in new[] { "RepoPath", "SettingsPath" })
        {
            var label = View<TextBlock>(name);
            label.Text = repo;
            label.ToolTip = repo;
        }
        View<TextBlock>("Version").Text = String.IsNullOrEmpty(repoVersion) ? "—" : "v" + repoVersion;
        UpdatePullLabel();
        RenderTargets();

    }

    private Edition SelectedTarget()
    {
        var item = targets.SelectedItem as ListBoxItem;
        return item == null ? null : item.Tag as Edition;
    }

    private static readonly string[][] EditionRows = {
        new[] { "Stable", "Discord", "#5865F2" }, new[] { "PTB", "DiscordPTB", "#38BDF8" },
        new[] { "Canary", "DiscordCanary", "#FEE75C" }, new[] { "Dev", "DiscordDevelopment", "#09090B" }
    };

    private void FindTargets()
    {
        editions.Clear();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string profileLocal = Path.Combine(profile, "AppData", "Local");
        foreach (var entry in EditionRows)
        {
            var edition = FindEdition(entry[0], Path.Combine(local, entry[1]), entry[1]);
            if (edition == null && !String.Equals(local, profileLocal, StringComparison.OrdinalIgnoreCase))
                edition = FindEdition(entry[0], Path.Combine(profileLocal, entry[1]), entry[1]);
            if (edition != null) editions.Add(entry[0], edition);
        }
    }

    private void RenderTargets()
    {
        renderingTargets = true;
        targets.Items.Clear();
        string expected = Path.Combine(repo, "dist", "patcher.js");
        foreach (var entry in EditionRows)
        {
            Edition edition;
            editions.TryGetValue(entry[0], out edition);
            bool installed = edition != null && edition.Patched;
            string state = T(edition == null ? "NotDetected" : !installed ? "Detected" :
                edition.Patcher == null ? "CheckInstall" : !edition.PatcherExists ? "MissingBuild" :
                String.Equals(expected, edition.Patcher, StringComparison.OrdinalIgnoreCase) ? "Installed" : "OtherBuild");
            // Icon, then the name above its state, then the button: a long state has room to wrap.
            var row = new Grid();
            for (int column = 0; column < 3; column++)
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = column == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            var badge = new TextBlock { Text = state, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            badge.SetResourceReference(TextBlock.ForegroundProperty, installed ? edition.PatcherExists ? "Good" : "Warning" : "Muted");
            bool dev = entry[0] == "Dev";
            var icon = new ActionIcon(IconKind.Discord, 22, new SolidColorBrush(ParseColor(entry[2])))
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var iconBadge = new Border
            {
                Width = 24, Height = 24, Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center, Child = icon
            };
            if (dev) icon.SetResourceReference(ActionIcon.InkProperty, "DevInk");
            row.Children.Add(iconBadge);
            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(new TextBlock { Text = entry[0] });
            label.Children.Add(badge);
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            if (edition != null)
            {
                var open = OpenEditionButton(edition);
                Grid.SetColumn(open, 2);
                row.Children.Add(open);
            }
            var item = new ListBoxItem { Content = row, Uid = entry[0], Tag = edition, IsEnabled = edition != null };
            WireActionIcon(item, icon);
            if (edition != null) item.ToolTip = edition.Folder + (edition.Patcher == null ? "" : "\n" + edition.Patcher);
            AutomationProperties.SetName(item, entry[0] + " · " + state);
            targets.Items.Add(item);
            ObserveControl(item);
            if (edition != null && entry[0] == selectedEdition) targets.SelectedItem = item;
        }
        if (!hasRenderedTargets && targets.SelectedItem == null)
            targets.SelectedItem = targets.Items.Cast<ListBoxItem>().FirstOrDefault(item => item.Tag != null);
        if (targets.SelectedItem is ListBoxItem) selectedEdition = ((ListBoxItem)targets.SelectedItem).Uid;
        hasRenderedTargets = true;
        renderingTargets = false;
        View<TextBlock>("TargetCount").Text = editions.Count + "/4";
        var shared = EditionRows.Select(row => row[0]).Where(name => editions.ContainsKey(name)
            && String.Equals(editions[name].Patcher, expected, StringComparison.OrdinalIgnoreCase)).ToArray();
        View<TextBlock>("SharedBuild").Text = shared.Length < 2 ? T("SharedDefault")
            : String.Format(T("SharedEditions"), String.Join(", ", shared.Take(shared.Length - 1)), shared.Last());
        UpdateControls();
    }

    // Opens this edition without changing the selected one.
    private Button OpenEditionButton(Edition edition)
    {
        string name = String.Format(T("OpenEditionName"), edition.Name);
        var button = new Button { Content = T("OpenEdition"), Style = (Style)window.Resources["Compact"], MinHeight = 26,
            Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, -4, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = name };
        AutomationProperties.SetName(button, name);
        button.Click += async (s, e) => await RunDiscordStep(true, edition);
        ObserveControl(button);
        return button;
    }

    private static Edition FindEdition(string name, string folder, string processName)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;
            var app = Directory.EnumerateDirectories(folder, "app-*")
                .Where(path => Directory.Exists(Path.Combine(path, "resources")))
                .OrderByDescending(path => path, StringComparer.Ordinal)
                .FirstOrDefault();
            if (app == null || !File.Exists(Path.Combine(app, processName + ".exe"))) return null;
            string resources = Path.Combine(app, "resources");
            string original = Path.Combine(resources, "_app.asar");
            bool patched = File.Exists(original);
            if (!patched && !File.Exists(Path.Combine(resources, "app.asar"))
                && !File.Exists(Path.Combine(resources, "app", "index.js"))) return null;
            string patcher = patched && new FileInfo(original).Length > 16 ? ReadPatcher(resources) : null;
            return new Edition { Name = name, Folder = folder, Resources = resources, Patched = patched, Patcher = patcher,
                PatcherExists = patcher != null && File.Exists(patcher), Executable = Path.Combine(app, processName + ".exe") };
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string ReadPatcher(string resources)
    {
        try
        {
            foreach (string shim in new[] { Path.Combine(resources, "app.asar"), Path.Combine(resources, "app", "index.js") })
            {
                var file = new FileInfo(shim);
                if (!file.Exists || file.Length > 65536) continue;
                foreach (Match match in Regex.Matches(File.ReadAllText(shim), @"require\s*\(\s*(""(?:\\.|[^""\\])*"")"))
                {
                    string path = FullLocalPath(new JavaScriptSerializer().Deserialize<string>(match.Groups[1].Value));
                    if (path != null && Path.GetFileName(path).Equals("patcher.js", StringComparison.OrdinalIgnoreCase)) return path;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        return null;
    }

    private sealed class PluginEntry
    {
        public string Path, Name;
    }

    private sealed class PluginScan
    {
        public readonly List<PluginEntry> Entries = new List<PluginEntry>();
        public bool Partial;
    }

    private int pluginScanGeneration;
    private PluginScan pluginScan;

    private async void RefreshPlugins()
    {
        int generation = ++pluginScanGeneration;
        string root = Path.Combine(repo, "src", "userplugins");
        pluginScan = null;
        pluginInventoryNotice = null;
        RenderPlugins();
        var ui = new DispatcherSynchronizationContext(window.Dispatcher, DispatcherPriority.Background);
        var scan = await Task.Run(() => ScanPlugins(root)).ConfigureAwait(false);
        ui.Post(_ =>
        {
            if (generation != pluginScanGeneration) return;
            pluginScan = scan;
            pluginInventoryNotice = scan.Partial ? "PluginReadError" : null;
            RenderPlugins();
        }, null);
    }

    private void RenderPlugins()
    {
        var list = View<ItemsControl>("PluginList");
        list.Items.Clear();
        var empty = View<TextBlock>("PluginEmpty");
        string search = View<TextBox>("PluginSearch").Text.Trim();
        empty.Text = pluginScan == null ? T("LoadingPlugins") : pluginScan.Entries.Count != 0 && search.Length != 0
            ? String.Format(T("NoPluginMatch"), search) : T("NoPlugins");
        if (pluginScan != null)
            foreach (var entry in pluginScan.Entries)
                if (Matches(entry.Name, search) || Matches(Path.GetFileName(entry.Path), search)) AddPlugin(entry.Path, entry.Name);
        empty.Visibility = list.Items.Count == 0 && pluginInventoryNotice == null ? Visibility.Visible : Visibility.Collapsed;
        UpdateNotice();
    }

    // Capitals and accents do not matter.
    private static bool Matches(string text, string search)
    {
        return CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    private static PluginScan ScanPlugins(string root)
    {
        var scan = new PluginScan();
        char[] buffer = null;
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(root).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string fileName = Path.GetFileName(entry);
                    bool enabled = !fileName.StartsWith(DisabledPrefix, StringComparison.Ordinal);
                    string original = enabled ? fileName : fileName.Substring(DisabledPrefix.Length);
                    if (original.StartsWith("_") || original.StartsWith(".") || original.Equals("index.ts", StringComparison.OrdinalIgnoreCase)) continue;
                    var attributes = File.GetAttributes(entry);
                    if (enabled && (attributes & FileAttributes.Hidden) != 0) continue;
                    string source = (attributes & FileAttributes.Directory) != 0
                        ? new[] { "index.ts", "index.tsx", "index.js", "index.jsx" }.Select(name => Path.Combine(entry, name)).FirstOrDefault(File.Exists)
                        : Regex.IsMatch(original, @"(?<!\.d)\.(?:tsx?|jsx?)$", RegexOptions.IgnoreCase) ? entry : null;
                    if (source == null) continue;
                    using (var reader = new StreamReader(source, true))
                    {
                        if (buffer == null) buffer = new char[128 * 1024];
                        int read = reader.ReadBlock(buffer, 0, buffer.Length);
                        string content = new string(buffer, 0, read);
                        var definition = Regex.Match(content, @"\bdefinePlugin\s*\(\s*\{");
                        if (!definition.Success)
                        {
                            if (read == buffer.Length) scan.Partial = true;
                            continue;
                        }
                        string metadata = content.Substring(definition.Index);
                        string name = PluginField(metadata, "name");
                        scan.Entries.Add(new PluginEntry { Path = entry, Name = name.Length == 0 ? original : name });
                    }
                }
                catch (IOException) { scan.Partial = true; }
                catch (UnauthorizedAccessException) { scan.Partial = true; }
            }
        }
        catch (DirectoryNotFoundException) { }
        catch (IOException) { scan.Partial = true; }
        catch (UnauthorizedAccessException) { scan.Partial = true; }
        catch (System.Security.SecurityException) { scan.Partial = true; }
        return scan;
    }

    private void AddPlugin(string entry, string name)
    {
        var card = new Border { Style = (Style)window.Resources["Card"], Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(16, 8, 8, 8) };
        var detail = new StackPanel();
        detail.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 42, ToolTip = name });
        detail.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel();
        var reveal = PluginFolderButton(name, entry);
        DockPanel.SetDock(reveal, Dock.Right);
        row.Children.Add(reveal);
        if (System.IO.Path.GetFileName(entry).StartsWith(DisabledPrefix, StringComparison.Ordinal))
        {
            var reactivate = ReactivateButton(entry);
            DockPanel.SetDock(reactivate, Dock.Right);
            row.Children.Add(reactivate);
            var state = DialogText(T("PluginAside"), 12, "Muted");
            detail.Children.Add(state);
        }
        row.Children.Add(detail);
        card.Child = row;
        View<ItemsControl>("PluginList").Items.Add(card);
    }

    private static string PluginField(string text, string field)
    {
        return Regex.Match(text, @"\b" + field + @"\s*:\s*([""'`])((?:\\.|(?!\1)[^\r\n])*)\1").Groups[2].Value;
    }
}
