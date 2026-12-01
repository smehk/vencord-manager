using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;

internal sealed partial class Launcher
{
    private readonly Color[] consoleColors = (Color[])sceneDefaults.Clone();
    private readonly int[] consolePresets = new int[8];
    private int consoleBackground;
    private bool syncingConsoleBackground;
    private ConsoleBackdrop consoleArt, consolePreview;
    private TextBlock consoleBackgroundTitle;
    private ComboBox consoleBackgroundChoice, consolePresetChoice;
    private Button consoleColorButton;
    private TextBox consoleColorHex;
    private StackPanel consoleBackgroundOptions;
    private readonly int[] sceneBrightness = {100,100,100,100,100,100,100,100};
    // Menu position → scene id in scene.jsx (5 and 6 are the legacy wordmark and the panel title).
    private static readonly int[] SceneEffects = {0,1,2,3,4,7,8,9};
    private static readonly Color[] sceneDefaults = {Colors.Transparent, Color.FromRgb(119,245,210), Color.FromRgb(157,125,247), Color.FromRgb(242,91,208), Color.FromRgb(136,171,230), Color.FromRgb(146,146,146), Color.FromRgb(199,85,247), Color.FromRgb(168,85,247)};
    private static readonly Color[] sceneSwatches = {Colors.Magenta, Color.FromRgb(0,188,195), Color.FromRgb(117,75,190), Color.FromRgb(13,141,106), Colors.Coral, Colors.Gold, Colors.DeepSkyBlue, Colors.Orchid, Colors.LimeGreen, Colors.Silver, Colors.Salmon, Colors.RoyalBlue};

    private void LoadConsoleBackground(string[] lines)
    {
        if (lines.Length <= 9) return;
        string[] values = lines[9].Split('|');
        int choice;
        if (Int32.TryParse(values[0], out choice) && choice >= 0 && choice < consoleColors.Length)
            consoleBackground = choice;
        // Layout: choice | color,preset ×4 | brightness ×4 | color,preset ×3 | brightness ×3 (scenes 5–7 appended in 1.0.1).
        for (int i = 1; i < consoleColors.Length; i++)
        {
            int colorAt = i <= 4 ? 2 * i - 1 : 13 + 2 * (i - 5);
            int brightnessAt = i <= 4 ? 8 + i : 19 + (i - 5);
            Color color;
            int preset, brightness;
            if (colorAt < values.Length && TryAccentHex(values[colorAt], out color)) consoleColors[i] = color;
            if (colorAt + 1 < values.Length && Int32.TryParse(values[colorAt + 1], out preset) && preset >= 0 && preset <= 2) consolePresets[i] = preset;
            if (brightnessAt < values.Length && Int32.TryParse(values[brightnessAt], out brightness))
                sceneBrightness[i] = Math.Max(20, Math.Min(180, brightness));
        }
    }

    private string ConsoleBackgroundPreferences()
    {
        Func<int, string> pair = i => AccentHex(consoleColors[i]) + "|" + consolePresets[i];
        return consoleBackground + "|" + String.Join("|", Enumerable.Range(1, 4).Select(pair)) + "|" + String.Join("|", sceneBrightness.Skip(1).Take(4))
            + "|" + String.Join("|", Enumerable.Range(5, 3).Select(pair)) + "|" + String.Join("|", sceneBrightness.Skip(5));
    }

    private void InitializeConsoleBackground()
    {
        var host = View<Grid>("ConsoleBackgroundHost");
        consoleArt = new ConsoleBackdrop();
        AttachConsoleBackdrop(host, consoleArt);
        Grid.SetRowSpan(consoleArt, 2);
        consoleArt.SizeChanged += (s,e) => consoleArt.Clip = new RectangleGeometry(new Rect(e.NewSize), 10, 10);

        consoleBackgroundTitle = View<TextBlock>("SceneHeading");
        consoleBackgroundChoice = View<ComboBox>("SceneChoice");
        consoleBackgroundChoice.PreviewMouseWheel += ScrollSceneSettings;
        consoleBackgroundChoice.SelectionChanged += (s, e) =>
        {
            if (syncingConsoleBackground || consoleBackgroundChoice.SelectedIndex < 0) return;
            consoleBackground = consoleBackgroundChoice.SelectedIndex;
            UpdateConsoleBackground(true);
        };
        consoleBackgroundOptions = View<StackPanel>("SceneOptions");
        consoleColorButton = View<Button>("SceneColorButton");
        consoleColorButton.Click += (s, e) => PickConsoleColor();
        consoleColorHex = View<TextBox>("SceneHex");
        consoleColorHex.LostKeyboardFocus += (s, e) => CommitConsoleColor();
        consoleColorHex.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            CommitConsoleColor();
            e.Handled = true;
        };
        consolePresetChoice = View<ComboBox>("ScenePreset");
        consolePresetChoice.PreviewMouseWheel += ScrollSceneSettings;
        consolePresetChoice.SelectionChanged += (s, e) =>
        {
            if (syncingConsoleBackground || consoleBackground == 0 || consolePresetChoice.SelectedIndex < 0) return;
            consolePresets[consoleBackground] = consolePresetChoice.SelectedIndex;
            UpdateConsoleBackground(true);
        };
        var preview = View<Grid>("ScenePreview");
        consolePreview = new ConsoleBackdrop();
        AttachConsoleBackdrop(preview, consolePreview);
        var terminal = View<Grid>("SceneTerminal");
        terminal.SizeChanged += (s,e) => terminal.Clip = new RectangleGeometry(new Rect(e.NewSize), 9, 9);
        var layout = View<Grid>("SceneLayout");
        var frame = View<Border>("SceneFrame");
        layout.SizeChanged += (s,e) =>
        {
            bool stacked = e.NewSize.Width < 610;
            layout.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(7, GridUnitType.Star);
            Grid.SetColumn(frame, stacked ? 0 : 1);
            Grid.SetRow(frame, stacked ? 1 : 0);
            frame.Margin = stacked ? new Thickness(0,12,0,0) : new Thickness(16,0,0,0);
        };
        foreach (Color tint in sceneSwatches)
        {
            var chip = new System.Windows.Shapes.Ellipse { Width=14, Height=14, Fill=new SolidColorBrush(tint) };
            var button = new Button { Content=chip, Width=22, Padding=new Thickness(0), Style=(Style)window.Resources["Compact"], Background=Brushes.Transparent, ToolTip=AccentHex(tint) };
            AutomationProperties.SetName(button, AccentHex(tint));
            button.Click += (s,e) => { consoleColors[consoleBackground]=tint; UpdateConsoleBackground(true); };
            View<WrapPanel>("SceneSwatches").Children.Add(button);
        }
        var slider = View<Slider>("SceneBrightness");
        ElasticSlider.Apply(slider, null);
        slider.ValueChanged += (s,e) =>
        {
            if (syncingConsoleBackground || consoleBackground == 0) return;
            sceneBrightness[consoleBackground] = (int)Math.Round(e.NewValue);
            RefreshSceneBrightness();
        };
        slider.LostMouseCapture += (s,e) => SavePreferences();
        slider.PreviewMouseLeftButtonUp += (s,e) => SavePreferences();
        slider.KeyUp += (s,e) => SavePreferences();
        View<Button>("SceneReset").Click += (s,e) =>
        {
            consoleColors[consoleBackground] = sceneDefaults[consoleBackground];
            consolePresets[consoleBackground] = 0;
            sceneBrightness[consoleBackground] = 100;
            UpdateConsoleBackground(true);
        };
        InitializeWordmark();
    }

    private void ScrollSceneSettings(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        var scroll = View<ScrollViewer>("SettingsScroll");
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 3.0);
    }

    // keepPointer follows a drag outside the host. Only for hosts without controls of their own.
    private void AttachConsoleBackdrop(Grid host, ConsoleBackdrop art, bool keepPointer = false)
    {
        host.Children.Insert(0, art);
        bool held = false;
        // Positions are read on the effect itself: it can be larger than its host, and is never mirrored.
        host.MouseMove += (s, e) => art.Pointer("pointermove", e.GetPosition(art));
        host.MouseLeave += (s, e) => art.Pointer("pointerleave", new Point(-1, -1));
        host.PreviewMouseLeftButtonDown += (s, e) =>
        {
            art.Pointer("pointerdown", e.GetPosition(art));
            held = keepPointer && host.CaptureMouse();
        };
        host.PreviewMouseLeftButtonUp += (s, e) =>
        {
            art.Pointer("pointerup", e.GetPosition(art));
            if (!held) return;
            held = false;
            host.ReleaseMouseCapture();
        };
        host.LostMouseCapture += (s, e) =>
        {
            if (!held) return;
            held = false;
            art.Pointer("pointerup", System.Windows.Input.Mouse.GetPosition(art));
        };
    }
    private void TranslateConsoleBackground()
    {
        syncingConsoleBackground = true;
        consoleBackgroundTitle.Text = T("ConsoleBackground");
        consoleBackgroundChoice.ItemsSource = new[] { T("ConsoleBackgroundNone"), "Neon Glyphs", "Holo Mosaic", "Crystalized Ball", "Micro Slats", "Shape Waves", "CRT Warp", "Plasma Wave" };
        consoleBackgroundChoice.SelectedIndex = consoleBackground;
        consoleColorButton.ToolTip = T("ConsoleBackgroundColor");
        AutomationProperties.SetName(consoleColorButton, T("ConsoleBackgroundColor"));
        foreach (string label in new[]{"SceneActiveLabel","SceneColorLabel","SceneBrightnessLabel","SceneLiveLabel","SceneHint"})
            View<TextBlock>(label).Text = T(label);
        AutomationProperties.SetName(View<Slider>("SceneBrightness"),T("SceneBrightnessLabel"));
        View<Button>("SceneReset").Content = T("SceneReset");
        AutomationProperties.SetName(consoleBackgroundChoice, T("ConsoleBackground"));
        AutomationProperties.SetName(consoleColorHex, T("ConsoleBackgroundColor"));
        AutomationProperties.SetName(consolePresetChoice, T("ConsoleBackgroundPreset"));
        consoleArt.FailureText = consolePreview.FailureText = T("EffectRuntime");
        consoleArt.UnsupportedText = consolePreview.UnsupportedText = T("EffectUnsupported");
        TranslateWordmark();
        syncingConsoleBackground = false;
        UpdateConsoleBackground(false);
    }

    private void UpdateConsoleBackground(bool save)
    {
        syncingConsoleBackground = true;
        int choice = consoleBackground;
        consoleBackgroundOptions.Visibility = choice == 0 ? Visibility.Collapsed : Visibility.Visible;
        consolePresetChoice.ItemsSource = T("ConsoleBackgroundPresets" + choice).Split('|');
        consolePresetChoice.SelectedIndex = consolePresets[choice];
        consoleColorHex.Text = AccentHex(consoleColors[choice]);
        var brush = new SolidColorBrush(consoleColors[choice]);
        View<Border>("SceneColorChip").Background = brush;
        View<System.Windows.Shapes.Ellipse>("SceneLiveDot").Fill = choice == 0 ? (Brush)window.FindResource("Muted") : brush;
        View<Slider>("SceneBrightness").Background = brush;
        View<Slider>("SceneBrightness").Value = sceneBrightness[choice];
        foreach (Button swatch in View<WrapPanel>("SceneSwatches").Children)
        {
            var dot = (System.Windows.Shapes.Ellipse)swatch.Content;
            dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Text");
            dot.StrokeThickness = ((SolidColorBrush)dot.Fill).Color == consoleColors[choice] ? 2 : 0;
        }
        RefreshSceneBrightness();
        RefreshTitleEffect();
        consoleArt.SetEffect(SceneEffects[choice], consolePresets[choice], consoleColors[choice]);
        consolePreview.SetEffect(SceneEffects[choice], consolePresets[choice], consoleColors[choice]);
        syncingConsoleBackground = false;
        if (save) SavePreferences();
    }

    private void RefreshSceneBrightness()
    {
        int value = sceneBrightness[consoleBackground];
        View<TextBlock>("ScenePercent").Text = value + "%";
        consoleArt.SetBrightness(value);
        consolePreview.SetBrightness(value);
    }

    private void CommitConsoleColor()
    {
        if (syncingConsoleBackground || consoleBackground == 0) return;
        Color color;
        if (TryAccentHex(consoleColorHex.Text, out color) && color != consoleColors[consoleBackground])
        {
            consoleColors[consoleBackground] = color;
            UpdateConsoleBackground(true);
        }
        else consoleColorHex.Text = AccentHex(consoleColors[consoleBackground]);
    }

    private void PickConsoleColor()
    {
        if (consoleBackground == 0) return;
        int scene = consoleBackground;
        colorPicker.Open(consoleColorButton, T("ConsoleBackgroundColor"), consoleColors[scene], color =>
        {
            if (scene != consoleBackground) return;
            consoleColors[scene] = color;
            UpdateConsoleBackground(false);
        }, SavePreferences);
    }
}
