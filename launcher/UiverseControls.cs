using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using VectorPath = System.Windows.Shapes.Path;
using FilePath = System.IO.Path;

internal sealed partial class Launcher
{
    private readonly SolidColorBrush commandRing = new SolidColorBrush();
    private readonly SolidColorBrush commandInnerRing = new SolidColorBrush();
    private double commandFocus;

    private void InitializeUiverseControls()
    {
        View<Border>("CommandFrame").BorderBrush = commandRing;
        View<Border>("CommandInset").BorderBrush = commandInnerRing;
        input.IsKeyboardFocusWithinChanged += (s, e) =>
        {
            double start = commandFocus;
            double end = input.IsKeyboardFocusWithin ? 1 : 0;
            motion.Play(input, 190, p =>
            {
                commandFocus = start + (end - start) * p;
                PaintCommandFocus();
            });
        };
    }

    // Coslac's inset input, built from two solid rims to avoid a full-surface blur.
    private void PaintCommandFocus()
    {
        commandRing.Color = Mix(BrushColor("OutlineRest"), BrushColor("AccentEdge"), commandFocus * .38);
        commandInnerRing.Color = Mix(BrushColor("CommandWellEdge"), BrushColor("AccentEdge"), commandFocus);
    }

    private Button PluginFolderButton(string name, string entry)
    {
        var icon = CreateActionIcon(IconKind.FolderOpen, 20, "AccentInk");
        string label = String.Format(T("RevealPlugin"), name);
        var button = new Button
        {
            Uid = "PluginFolder", Style = (Style)window.Resources["Round"],
            Padding = new Thickness(0), Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Content = icon, ToolTip = T("RevealInExplorer")
        };
        AutomationProperties.SetName(button, label);
        WireActionIcon(button, icon);
        button.Click += (s, e) => RevealPlugin(entry);
        ObserveControl(button);
        return button;
    }

    private void RevealPlugin(string entry)
    {
        if (!File.Exists(entry) && !Directory.Exists(entry))
        {
            ReportNotice("RevealMissing");
            RefreshPlugins();
            return;
        }
        try
        {
            string explorer = FilePath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using (Process.Start(explorer, "/select," + QuoteArgument(entry))) { }
        }
        catch (Win32Exception) { ReportNotice("RevealFailed"); }
    }
}
