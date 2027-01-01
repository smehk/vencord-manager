using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Finds the texts that do not fit: cut off, shortened with an ellipsis, or with a word broken in two.
internal static class TextFit
{
    private const double Slack = 1.5;

    internal static bool ReadableDetail(TextBox text, string complete)
    {
        text.ApplyTemplate();
        text.UpdateLayout();
        if (!text.IsVisible || !text.IsReadOnly || !text.IsTabStop || text.Text != complete ||
            text.TextWrapping != TextWrapping.Wrap || text.ExtentWidth > text.ViewportWidth + Slack ||
            text.GetLineIndexFromCharacterIndex(complete.Length - 1) < 1) return false;
        text.ScrollToEnd();
        text.UpdateLayout();
        var last = text.GetRectFromCharacterIndex(complete.Length - 1);
        return !last.IsEmpty && last.Top >= -Slack && last.Bottom <= text.ActualHeight + Slack;
    }

    internal static List<string> Problems(FrameworkElement root)
    {
        root.UpdateLayout();
        var found = new List<string>();
        foreach (var text in Descendants(root).OfType<TextBlock>())
        {
            if (!text.IsVisible || String.IsNullOrWhiteSpace(text.Text) || IsDecoration(text)) continue;
            string problem = Problem(text, root);
            if (problem != null) found.Add(problem + " : " + (text.Name.Length == 0 ? "" : text.Name + " ") + "« " + text.Text + " »");
        }
        return found;
    }

    private static string Problem(TextBlock text, FrameworkElement root)
    {
        bool wraps = text.TextWrapping != TextWrapping.NoWrap;
        Size needed = Measure(text, text.Text, wraps ? text.ActualWidth + Slack : Double.PositiveInfinity);
        if ((!wraps && needed.Width > text.ActualWidth + Slack) || needed.Height > text.ActualHeight + Slack)
            return text.TextTrimming == TextTrimming.None ? "coupé" : "raccourci";
        // Paths are allowed to break anywhere.
        if (wraps && text.FontFamily.Source != "Consolas")
            foreach (string word in text.Text.Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                if (word.IndexOf('\\') < 0 && word.IndexOf('/') < 0 && Measure(text, word, Double.PositiveInfinity).Width > text.ActualWidth + Slack) return "mot coupé";

        var area = new Rect(0, 0, text.ActualWidth, text.ActualHeight);
        bool scrolls = false;
        for (DependencyObject node = text; node != null; node = VisualTreeHelper.GetParent(node))
        {
            var visual = node as FrameworkElement;
            if (visual == null) continue;
            var presenter = visual as ScrollContentPresenter;
            if (presenter != null && presenter.ScrollOwner != null && presenter.ScrollOwner.ScrollableHeight > 0) scrolls = true;
            Rect shown = visual == text ? area : text.TransformToAncestor(visual).TransformBounds(area);
            Geometry clip = VisualTreeHelper.GetClip(visual);
            Rect limit = clip != null ? clip.Bounds : new Rect(visual.RenderSize);
            if (clip != null || visual == root)
            {
                if (shown.Left < limit.Left - Slack || shown.Right > limit.Right + Slack) return "coupé sur le côté";
                if (!scrolls && (shown.Top < limit.Top - Slack || shown.Bottom > limit.Bottom + Slack)) return "coupé en hauteur";
            }
            if (visual == root) break;
        }
        return null;
    }

    private static Size Measure(TextBlock model, string value, double width)
    {
        var copy = new TextBlock
        {
            Text = value, FontFamily = model.FontFamily, FontSize = model.FontSize, FontWeight = model.FontWeight, FontStyle = model.FontStyle,
            FontStretch = model.FontStretch, Padding = model.Padding, LineHeight = model.LineHeight, TextWrapping = model.TextWrapping,
            FlowDirection = model.FlowDirection, Language = model.Language, UseLayoutRounding = model.UseLayoutRounding
        };
        // Text widths depend on the display scale.
        VisualTreeHelper.SetRootDpi(copy, VisualTreeHelper.GetDpi(model));
        TextOptions.SetTextFormattingMode(copy, TextOptions.GetTextFormattingMode(model));
        copy.Measure(new Size(width, Double.PositiveInfinity));
        return copy.DesiredSize;
    }

    // The animated title has its own sizing rules and is checked by EffectsTest.
    private static bool IsDecoration(DependencyObject node)
    {
        for (; node != null; node = VisualTreeHelper.GetParent(node))
            if (node is FrameworkElement && ((FrameworkElement)node).Name == "WordmarkHost") return true;
        return false;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            yield return child;
            foreach (var inner in Descendants(child)) yield return inner;
        }
    }
}
