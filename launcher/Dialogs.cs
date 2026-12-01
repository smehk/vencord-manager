using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

internal sealed partial class Launcher
{
    private int openDialogs;

    private bool Confirm(string message)
    {
        return Ask(message, "Proceed", null, "GoBack") == "Proceed";
    }

    private string Ask(string message, string primary, string secondary, string cancel)
    {
        // The first paragraph is the question, the rest is detail.
        int split = message.IndexOf("\n\n", StringComparison.Ordinal);
        var body = new StackPanel();
        body.Children.Add(DialogHeading(split < 0 ? message : message.Substring(0, split)));
        if (split >= 0)
        {
            var detail = DialogText(message.Substring(split + 2), 13, "Muted");
            detail.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(detail);
        }
        return ShowDialogCard(body, message, primary, secondary, cancel);
    }

    // Every window starts with the same heading. A single sentence used as a title takes no final period.
    private static TextBlock DialogHeading(string text)
    {
        if (text.EndsWith(".") && text.IndexOf(". ", StringComparison.Ordinal) < 0) text = text.TrimEnd('.');
        var heading = DialogText(text, 16, "Text");
        heading.FontWeight = FontWeights.SemiBold;
        return heading;
    }

    private static TextBlock DialogText(string text, double size, string role)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size, LineHeight = size * 1.45 };
        block.SetResourceReference(TextBlock.ForegroundProperty, role);
        return block;
    }

    private string ShowDialogCard(UIElement content, string name, string primary, string secondary, string cancel)
    {
        const double shadow = 28;
        var dialog = new Window
        {
            Title = window.Title, Owner = window, FlowDirection = window.FlowDirection, Language = window.Language,
            Width = Math.Min(secondary == null ? 460 : 540, window.ActualWidth - 48) + 2 * shadow, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            FontFamily = window.FontFamily, FontSize = window.FontSize, UseLayoutRounding = true
        };
        AutomationProperties.SetName(dialog, name);
        dialog.Resources.MergedDictionaries.Add(window.Resources);
        dialog.SetResourceReference(Control.ForegroundProperty, "Text");
        TextOptions.SetTextRenderingMode(dialog, TextRenderingMode.Grayscale);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, -4, 0) };
        string result = cancel;
        // The main action comes last, where the eye ends.
        foreach (string key in new[] { cancel, secondary, primary })
        {
            if (key == null) continue;
            string choice = key;
            var button = new Button
            {
                Content = T(choice), Margin = new Thickness(4, 8, 4, 0), Padding = new Thickness(16, 6, 16, 6),
                MinHeight = 36, MinWidth = 96, IsCancel = choice == cancel, Style = (Style)window.Resources["Pill"]
            };
            if (choice == (primary ?? cancel))
            {
                button.Uid = "Primary";
                button.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
            }
            button.Click += (s, e) => { result = choice; dialog.DialogResult = choice != cancel; };
            buttons.Children.Add(button);
            ObserveControl(button);
            if (choice == cancel) dialog.Loaded += (s, e) => button.Focus();
        }

        var body = new StackPanel { Margin = new Thickness(24) };
        // A long content scrolls, so the buttons always stay on the screen.
        var scroll = new ScrollViewer { Content = content, MaxHeight = Math.Max(160, window.ActualHeight - 215), Focusable = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            FocusVisualStyle = (Style)window.Resources["KeyboardCue"] };
        AutomationProperties.SetName(scroll, name);
        dialog.Loaded += (s, e) => scroll.Focusable = scroll.ScrollableHeight > 0;
        body.Children.Add(scroll);
        body.Children.Add(buttons);

        // The shadow sits on its own layer: an effect on the card would blur its text.
        var depth = new Border { Margin = new Thickness(shadow),
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = .55 } };
        depth.SetResourceReference(Border.BackgroundProperty, "Side");
        depth.SetResourceReference(Border.CornerRadiusProperty, "RadiusLarge");
        var card = new Border { Margin = new Thickness(shadow), BorderThickness = new Thickness(1), Child = body };
        card.SetResourceReference(Border.BackgroundProperty, "Side");
        card.SetResourceReference(Border.CornerRadiusProperty, "RadiusLarge");
        card.SetResourceReference(Border.BorderBrushProperty, "Line");
        var surface = new Grid { RenderTransformOrigin = new Point(.5, .5) };
        surface.Children.Add(depth);
        surface.Children.Add(card);
        var zoom = new ScaleTransform();
        surface.RenderTransform = zoom;
        surface.Opacity = 0;
        dialog.Content = surface;
        dialog.Loaded += (s, e) => motion.Play(surface, QuickMotion, p =>
        {
            surface.Opacity = p;
            zoom.ScaleX = zoom.ScaleY = .96 + .04 * p;
        });

        openDialogs++;
        FadeLayer("Scrim", true, QuickMotion);
        try { dialog.ShowDialog(); }
        finally
        {
            motion.Cancel(surface);
            if (--openDialogs == 0) FadeLayer("Scrim", false, QuickMotion);
            QueueUpdatePage();
        }
        return result;
    }

    private void FadeLayer(string name, bool visible, int duration)
    {
        var layer = View<Border>(name);
        double from = layer.Visibility == Visibility.Visible ? layer.Opacity : 0;
        if (visible) { layer.Opacity = from; layer.Visibility = Visibility.Visible; }
        motion.Play(layer, duration, p =>
        {
            layer.Opacity = from + ((visible ? 1 : 0) - from) * p;
            if (!visible && p == 1) layer.Visibility = Visibility.Collapsed;
        });
    }

    private bool ConfirmImport(PluginSelection selection)
    {
        int count = selection.Plugins.Count;
        string names = String.Join(", ", selection.Plugins.Take(8).Select(plugin => plugin.Name)) + (count > 8 ? "…" : "");
        string title = count == 1 ? String.Format(T("PluginImportOne"), names) : String.Format(T("PluginImportMany"), count);
        var body = new StackPanel();
        body.Children.Add(ImportHeader(title, count == 1 ? null : names));

        var target = new StackPanel();
        target.Children.Add(DialogText(T("PluginImportTarget"), 12, "Muted"));
        var path = DialogText(selection.Root, 12, "Text");
        path.FontFamily = new FontFamily("Consolas");
        path.FlowDirection = FlowDirection.LeftToRight;
        path.HorizontalAlignment = HorizontalAlignment.Left;
        path.Margin = new Thickness(0, 3, 0, 0);
        target.Children.Add(path);
        body.Children.Add(ImportWell(target));
        if (selection.Issues.Count != 0)
        {
            var skipped = new StackPanel();
            skipped.Children.Add(DialogText(T("PluginImportSkipped"), 12, "Muted"));
            AddIssues(skipped, selection);
            body.Children.Add(ImportWell(skipped));
        }
        body.Children.Add(ImportSign(T("PluginImportTrust")));
        return ShowDialogCard(body, title, "PluginImportAdd", null, "GoBack") == "PluginImportAdd";
    }

    private void ShowImportIssues(PluginSelection selection)
    {
        var first = selection.Issues[0];
        bool single = selection.Issues.Count == 1;
        string title = !single ? T("PluginIssueMany")
            : String.Format(T(first.Reason == "PluginIssueNone" ? "PluginIssueNotPlugin" : "PluginIssueTitle"), first.Item);
        var body = new StackPanel();
        body.Children.Add(ImportHeader(title, null));
        var reasons = new StackPanel();
        if (single) reasons.Children.Add(DialogText(IssueText(first), 13, "Text"));
        else AddIssues(reasons, selection);
        body.Children.Add(ImportWell(reasons));
        var help = DialogText(T("PluginIssueHelp"), 13, "Muted");
        help.Margin = new Thickness(0, 16, 0, 0);
        body.Children.Add(help);
        ShowDialogCard(body, title, null, null, "PluginIssueClose");
    }

    private string IssueText(PluginIssue issue)
    {
        return String.Format(T(issue.Reason), issue.Detail);
    }

    private void AddIssues(StackPanel host, PluginSelection selection)
    {
        foreach (var issue in selection.Issues.Take(5))
        {
            var name = DialogText(issue.Item, 13, "Text");
            name.FontWeight = FontWeights.SemiBold;
            name.Margin = new Thickness(0, host.Children.Count == 0 ? 0 : 8, 0, 0);
            host.Children.Add(name);
            host.Children.Add(DialogText(IssueText(issue), 12, "Muted"));
        }
        if (selection.Issues.Count <= 5) return;
        var more = DialogText(String.Format(T("PluginIssueMore"), selection.Issues.Count - 5), 12, "Muted");
        more.Margin = new Thickness(0, 8, 0, 0);
        host.Children.Add(more);
    }

    private FrameworkElement ImportHeader(string title, string detail)
    {
        var header = new DockPanel();
        var tile = new Border { Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Top, Child = CreateActionIcon(IconKind.FolderOpen, 20, "Text") };
        ((FrameworkElement)tile.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)tile.Child).VerticalAlignment = VerticalAlignment.Center;
        tile.SetResourceReference(Border.BackgroundProperty, "Control");
        tile.SetResourceReference(Border.CornerRadiusProperty, "RadiusMedium");
        DockPanel.SetDock(tile, Dock.Left);
        header.Children.Add(tile);
        var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        heading.Children.Add(DialogHeading(title));
        if (detail != null) heading.Children.Add(DialogText(detail, 12, "Muted"));
        header.Children.Add(heading);
        return header;
    }

    private static Border ImportWell(UIElement content)
    {
        var well = new Border { Uid = "Well", Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 16, 0, 0), Child = content };
        well.SetResourceReference(Border.CornerRadiusProperty, "RadiusMedium");
        well.SetResourceReference(Border.BackgroundProperty, "Control");
        return well;
    }

    private static FrameworkElement ImportSign(string text)
    {
        var trust = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        var sign = new Path { Width = 16, Height = 16, Stretch = Stretch.Uniform, StrokeThickness = 1.5, Margin = new Thickness(0, 1, 8, 0),
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Top, SnapsToDevicePixels = false, Data = Geometry.Parse("M12,3 L22,20 H2 Z M12,10 V14 M12,17 V17.01") };
        sign.SetResourceReference(Shape.StrokeProperty, "Warning");
        DockPanel.SetDock(sign, Dock.Left);
        trust.Children.Add(sign);
        trust.Children.Add(DialogText(text, 13, "Muted"));
        return trust;
    }
}
