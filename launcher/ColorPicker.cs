using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

// A small color picker that opens under its button. Every change is reported at once, so the preview follows the pointer.
internal sealed class ColorPicker
{
    private const double FieldWidth = 232, FieldHeight = 138, ThumbSize = 18;
    private readonly Popup popup;
    private readonly Grid field = new Grid { Width = FieldWidth, Height = FieldHeight, Focusable = true, Cursor = Cursors.Cross };
    private readonly SolidColorBrush hueBrush = new SolidColorBrush(), currentBrush = new SolidColorBrush();
    private readonly TranslateTransform thumb = new TranslateTransform();
    private readonly Slider hueSlider;
    private readonly TextBox hex;
    private readonly Stopwatch sinceClosed = new Stopwatch();
    private double hue, saturation, value;
    private bool syncing, edited;
    private UIElement target;
    private Action<Color> changed;
    private Action closed;

    public ColorPicker(Window window)
    {
        var spectrum = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
        for (int step = 0; step <= 6; step++) spectrum.GradientStops.Add(new GradientStop(FromHsv(step * 60, 1, 1), step / 6.0));
        spectrum.Freeze();

        var rounded = new RectangleGeometry(new Rect(0, 0, FieldWidth, FieldHeight), 8, 8);
        rounded.Freeze();
        var colors = new Grid { Clip = rounded };
        colors.Children.Add(new Rectangle { Fill = hueBrush });
        colors.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
        colors.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        field.Children.Add(colors);
        field.Children.Add(new Ellipse
        {
            Width = ThumbSize, Height = ThumbSize, Stroke = Brushes.White, StrokeThickness = 2.5, Fill = currentBrush,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = thumb, IsHitTestVisible = false,
            Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 0, Opacity = .55 }
        });
        field.MouseLeftButtonDown += (s, e) => { field.Focus(); field.CaptureMouse(); PickAt(e.GetPosition(field)); e.Handled = true; };
        field.MouseMove += (s, e) => { if (field.IsMouseCaptured) PickAt(e.GetPosition(field)); };
        field.MouseLeftButtonUp += (s, e) => field.ReleaseMouseCapture();
        field.KeyDown += MoveWithKeys;

        hueSlider = new Slider
        {
            Template = (ControlTemplate)window.FindResource("AccentTrack"), Background = spectrum, Height = 30, Maximum = 360,
            SmallChange = 2, LargeChange = 15, IsMoveToPointEnabled = true, Margin = new Thickness(-11, 8, -11, 6),
            FocusVisualStyle = (Style)window.FindResource("KeyboardCue")
        };
        hueSlider.ValueChanged += (s, e) =>
        {
            if (syncing) return;
            hue = e.NewValue;
            // A gray has no hue to change: start from a visible color instead of ignoring the slider.
            if (saturation < .05) saturation = .65;
            if (value < .1) value = 1;
            Report();
        };

        hex = new TextBox { Style = (Style)window.FindResource("Field"), MaxLength = 7, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(8, 0, 0, 0) };
        hex.KeyDown += (s, e) => { if (e.Key == Key.Enter) { CommitHex(); e.Handled = true; } };
        hex.LostKeyboardFocus += (s, e) => CommitHex();
        var chip = new Border { Width = 36, Height = 36, Background = currentBrush, BorderThickness = new Thickness(1) };
        chip.SetResourceReference(Border.CornerRadiusProperty, "RadiusSmall");
        chip.SetResourceReference(Border.BorderBrushProperty, "OutlineRest");
        var bottom = new DockPanel();
        DockPanel.SetDock(chip, Dock.Left);
        bottom.Children.Add(chip);
        bottom.Children.Add(hex);

        var body = new StackPanel { Margin = new Thickness(16) };
        body.Children.Add(field);
        body.Children.Add(hueSlider);
        body.Children.Add(bottom);
        var card = new Border { BorderThickness = new Thickness(1), Margin = new Thickness(0, 4, 0, 0), Child = body };
        card.SetResourceReference(Border.CornerRadiusProperty, "RadiusLarge");
        card.Resources.MergedDictionaries.Add(window.Resources);
        card.SetResourceReference(Border.BackgroundProperty, "Side");
        card.SetResourceReference(Border.BorderBrushProperty, "Line");

        popup = new Popup { Child = card, AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.Bottom,
            PopupAnimation = PopupAnimation.Fade, FlowDirection = FlowDirection.LeftToRight };
        card.PreviewKeyDown += (s, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            popup.IsOpen = false;
            target.Focus();
        };
        popup.Closed += (s, e) =>
        {
            CommitHex();
            sinceClosed.Restart();
            if (edited && closed != null) closed();
        };
    }

    public bool IsOpen { get { return popup.IsOpen; } }
    public void Close() { popup.IsOpen = false; }

    // changed receives each new color; closed runs once at the end, only when something changed.
    public void Open(UIElement button, string name, Color color, Action<Color> onChange, Action onClose)
    {
        // The click that closes the picker is also a click on its button: it must not open it again.
        if (button == target && sinceClosed.IsRunning && sinceClosed.ElapsedMilliseconds < 250) return;
        popup.IsOpen = false;
        target = button;
        changed = onChange;
        closed = onClose;
        edited = false;
        AutomationProperties.SetName(field, name);
        AutomationProperties.SetName(hueSlider, name);
        AutomationProperties.SetName(hex, name);
        Read(color);
        Paint();
        popup.PlacementTarget = button;
        popup.IsOpen = true;
        field.Focus();
    }

    private void Read(Color color)
    {
        double max = Math.Max(color.R, Math.Max(color.G, color.B)), min = Math.Min(color.R, Math.Min(color.G, color.B));
        value = max / 255;
        saturation = max == 0 ? 0 : (max - min) / max;
        // Grays keep the last hue, so the slider does not jump.
        if (max != min) hue = System.Drawing.Color.FromArgb(color.R, color.G, color.B).GetHue();
    }

    private void PickAt(Point point)
    {
        saturation = Clamp(point.X / FieldWidth);
        value = 1 - Clamp(point.Y / FieldHeight);
        Report();
    }

    private void MoveWithKeys(object sender, KeyEventArgs e)
    {
        double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? .1 : .02;
        if (e.Key == Key.Left) saturation = Clamp(saturation - step);
        else if (e.Key == Key.Right) saturation = Clamp(saturation + step);
        else if (e.Key == Key.Up) value = Clamp(value + step);
        else if (e.Key == Key.Down) value = Clamp(value - step);
        else return;
        e.Handled = true;
        Report();
    }

    private void CommitHex()
    {
        Color color;
        if (!Launcher.TryAccentHex(hex.Text, out color) || color == Current())
        {
            hex.Text = Launcher.AccentHex(Current());
            return;
        }
        Read(color);
        Report();
    }

    private void Report()
    {
        edited = true;
        Paint();
        if (changed != null) changed(Current());
    }

    private void Paint()
    {
        hueBrush.Color = FromHsv(hue, 1, 1);
        // The template paints its knob with the accent: here it shows the hue. WPF freezes resource brushes, so it gets a new one.
        hueSlider.Resources["Accent"] = new SolidColorBrush(hueBrush.Color);
        currentBrush.Color = Current();
        thumb.X = saturation * FieldWidth - ThumbSize / 2;
        thumb.Y = (1 - value) * FieldHeight - ThumbSize / 2;
        hex.Text = Launcher.AccentHex(Current());
        syncing = true;
        hueSlider.Value = hue;
        syncing = false;
    }

    private Color Current() { return FromHsv(hue, saturation, value); }
    private static double Clamp(double number) { return Math.Max(0, Math.Min(1, number)); }

    private static Color FromHsv(double hue, double saturation, double value)
    {
        Func<int, byte> channel = offset =>
        {
            double k = (offset + hue / 60) % 6;
            return (byte)Math.Round(255 * (value - value * saturation * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1))));
        };
        return Color.FromRgb(channel(5), channel(3), channel(1));
    }
}
