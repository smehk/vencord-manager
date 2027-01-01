using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

// Native WPF port of React Bits "Elastic Slider" (reactbits.dev/components/elastic-slider, MIT + Commons Clause),
// with the demo settings icons=none, thickness=7, growOnHover=false, valuePosition=none.
// The spring constants, rubber-band curve and paint rules follow ElasticSlider.jsx at revision 8252a56.
// It skins a regular Slider, so Value, ValueChanged, keyboard commands and UI Automation keep working.
internal sealed class ElasticSlider
{
    private const double Thickness = 7, ActiveThickness = 12, MaxStretch = 50, Bounce = .5, RestOpacity = .7;
    private const double Tau = Math.PI * 2;
    private static readonly DependencyProperty SkinProperty =
        DependencyProperty.RegisterAttached("ElasticSkin", typeof(ElasticSlider), typeof(ElasticSlider));

    private readonly Slider slider;
    private readonly Grid body = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly Border track = new Border { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border range = new Border { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ScaleTransform stretch = new ScaleTransform();
    private readonly RectangleGeometry trackClip = new RectangleGeometry(), rangeClip = new RectangleGeometry();
    private double p, vp, target, s, vs, a, va, goal;
    private int side = 1;
    private bool held, dragging, focused, running, ready, syncing, tinted;
    private TimeSpan last;

    private ElasticSlider(Slider slider, string rangeRole)
    {
        this.slider = slider;
        track.Height = Thickness;
        track.RenderTransform = stretch;
        track.Clip = trackClip;
        track.SetResourceReference(Border.BackgroundProperty, "Text");
        track.Child = range;
        range.Clip = rangeClip;
        if (rangeRole != null) range.SetResourceReference(Border.BackgroundProperty, rangeRole);
        else BindingOperations.SetBinding(range, Border.BackgroundProperty, new Binding("Background") { Source = slider });
        body.Children.Add(track);
        track.Loaded += (o, e) => TintTrack();
        body.SizeChanged += (o, e) => Paint();

        // A template can only describe elements, so it holds an empty frame that receives the live visuals.
        var template = new ControlTemplate(typeof(Slider));
        var host = new FrameworkElementFactory(typeof(Border), HostName);
        host.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        template.VisualTree = host;
        slider.Template = template;
        Mount();
        slider.Height = 34;
        slider.Focusable = true;

        slider.ValueChanged += (o, e) => { if (!syncing) MoveTo(Fraction(e.NewValue)); };
        slider.PreviewMouseLeftButtonDown += Press;
        slider.PreviewMouseMove += (o, e) => { if (dragging) Follow(e.GetPosition(body).X); };
        slider.PreviewMouseLeftButtonUp += (o, e) => { if (dragging) slider.ReleaseMouseCapture(); };
        slider.LostMouseCapture += (o, e) => Release();
        slider.PreviewKeyDown += Key;
        slider.IsKeyboardFocusedChanged += (o, e) =>
        {
            focused = slider.IsKeyboardFocused && !dragging && InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            Refresh();
        };
        slider.IsEnabledChanged += (o, e) => body.Opacity = slider.IsEnabled ? Rest() : .45;
        slider.Unloaded += (o, e) => Stop();
        slider.Loaded += (o, e) =>
        {
            Mount();
            p = target = Fraction(slider.Value);
            ready = true;
            Paint();
        };
    }

    private const string HostName = "ElasticHost";

    private void Mount()
    {
        slider.ApplyTemplate();
        var host = slider.Template.FindName(HostName, slider) as Border;
        if (host == null || host.Child == body) return;
        var previous = body.Parent as Border;
        if (previous != null) previous.Child = null;
        host.Child = body;
    }

    // rangeRole: palette resource for the filled part, or null to use the Slider's own Background brush.
    internal static void Apply(Slider slider, string rangeRole)
    {
        if (slider.GetValue(SkinProperty) != null) return;
        slider.SetValue(SkinProperty, new ElasticSlider(slider, rangeRole));
    }

    private void TintTrack()
    {
        // color-mix(in srgb, currentColor 18%, transparent)
        var text = track.Background as SolidColorBrush;
        if (tinted || text == null) return;
        tinted = true;
        var brush = new SolidColorBrush();
        BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty, new Binding("Color")
        {
            Source = text, Converter = AlphaConverter.Instance, ConverterParameter = .18
        });
        track.Background = brush;
    }

    private double Span { get { return Math.Max(slider.Maximum - slider.Minimum, 1e-9); } }
    private double Fraction(double value) { return Clamp((value - slider.Minimum) / Span, 0, 1); }
    private static double Clamp(double v, double lo, double hi) { return Math.Min(hi, Math.Max(lo, v)); }
    private static double Rubber(double distance, double limit) { return limit > 0 ? 2 * (1 / (1 + Math.Exp(-distance / limit)) - .5) * limit : 0; }
    private double Rest() { return RestOpacity + (1 - RestOpacity) * a; }
    private double Step { get { return slider.TickFrequency > 0 && slider.IsSnapToTickEnabled ? slider.TickFrequency : slider.SmallChange > 0 ? slider.SmallChange : 0; } }

    private double Snap(double raw)
    {
        double next = Clamp(raw, slider.Minimum, slider.Maximum);
        double step = Step;
        if (step > 0) next = Clamp(slider.Minimum + Math.Round((next - slider.Minimum) / step) * step, slider.Minimum, slider.Maximum);
        return Math.Round(next, 10);
    }

    private void Commit(double next)
    {
        target = Fraction(next);
        Kick();
        if (next == slider.Value) return;
        syncing = true;
        try { slider.Value = next; }
        finally { syncing = false; }
    }

    private void MoveTo(double fraction)
    {
        if (!dragging) target = fraction;
        if (!ready) { p = fraction; Paint(); return; }
        Kick();
    }

    private void Press(object sender, MouseButtonEventArgs e)
    {
        if (!slider.IsEnabled || body.ActualWidth <= 0) return;
        e.Handled = true;
        slider.Focus();
        focused = false;
        dragging = true;
        slider.CaptureMouse();
        Refresh();
        Commit(Snap(slider.Minimum + Clamp(e.GetPosition(body).X / body.ActualWidth, 0, 1) * Span));
    }

    private void Follow(double position)
    {
        double length = Math.Max(1, body.ActualWidth);
        double fraction = position / length;
        double over = fraction < 0 ? -fraction * length : fraction > 1 ? (fraction - 1) * length : 0;
        if (over > 0)
        {
            held = true;
            side = fraction < 0 ? -1 : 1;
            s = Rubber(over, MaxStretch);
            vs = 0;
        }
        else held = false;
        Commit(Snap(slider.Minimum + Clamp(fraction, 0, 1) * Span));
    }

    private void Release()
    {
        if (!dragging) return;
        dragging = false;
        held = false;
        Refresh();
    }

    private void Key(object sender, KeyEventArgs e)
    {
        focused = true;
        Refresh();
        bool up = e.Key == System.Windows.Input.Key.Right || e.Key == System.Windows.Input.Key.Up || e.Key == System.Windows.Input.Key.PageUp || e.Key == System.Windows.Input.Key.End;
        bool down = e.Key == System.Windows.Input.Key.Left || e.Key == System.Windows.Input.Key.Down || e.Key == System.Windows.Input.Key.PageDown || e.Key == System.Windows.Input.Key.Home;
        if ((up && slider.Value >= slider.Maximum) || (down && slider.Value <= slider.Minimum)) Bump(up ? 1 : -1);
    }

    private void Bump(int direction)
    {
        if (held || Math.Abs(vs) > 40 || Math.Abs(s) > 2) return;
        side = direction;
        vs = MaxStretch * 5.5;
        Kick();
    }

    private void Refresh()
    {
        goal = dragging || focused ? 1 : 0;
        Kick();
    }

    private void Kick()
    {
        var owner = Window.GetWindow(slider);
        if (!SystemParameters.ClientAreaAnimation || (owner != null && Equals(owner.Tag, false)))
        {
            Stop();
            p = target; vp = 0; a = goal; va = 0;
            if (!held) { s = 0; vs = 0; }
            Paint();
            return;
        }
        if (running) return;
        running = true;
        last = TimeSpan.Zero;
        CompositionTarget.Rendering += Frame;
    }

    private void Stop()
    {
        if (!running) return;
        running = false;
        CompositionTarget.Rendering -= Frame;
    }

    private void Frame(object sender, EventArgs args)
    {
        var owner = Window.GetWindow(slider);
        if (!SystemParameters.ClientAreaAnimation || (owner != null && Equals(owner.Tag, false)))
        {
            Stop();
            p = target; vp = 0; a = goal; va = 0; s = vs = 0;
            Paint();
            return;
        }
        var now = ((RenderingEventArgs)args).RenderingTime;
        if (last == TimeSpan.Zero || now == last) { last = now; if (now == TimeSpan.Zero) return; }
        double elapsed = Clamp((now - last).TotalSeconds, 0, 1.0 / 20);
        last = now;
        int steps = Math.Max(1, (int)Math.Ceiling(elapsed / (1.0 / 240)));
        double dt = elapsed / steps;
        double fillOmega = Tau / (dragging ? .09 : .3), fillZeta = dragging ? 1 : .86;
        double stretchOmega = Tau / .42, stretchZeta = 1 - .9 * Bounce, activeOmega = Tau / .32;
        for (int i = 0; i < steps; i++)
        {
            vp += (-fillOmega * fillOmega * (p - target) - 2 * fillZeta * fillOmega * vp) * dt;
            p += vp * dt;
            if (!held)
            {
                vs += (-stretchOmega * stretchOmega * s - 2 * stretchZeta * stretchOmega * vs) * dt;
                s += vs * dt;
            }
            va += (-activeOmega * activeOmega * (a - goal) - 2 * .9 * activeOmega * va) * dt;
            a += va * dt;
        }
        bool settled = Math.Abs(p - target) < .0004 && Math.Abs(vp) < .002 &&
            (held || (Math.Abs(s) < .05 && Math.Abs(vs) < .5)) && Math.Abs(a - goal) < .002 && Math.Abs(va) < .005;
        if (settled)
        {
            p = target; vp = 0; a = goal; va = 0;
            if (!held) { s = 0; vs = 0; }
        }
        Paint();
        if (settled && !dragging) Stop();
    }

    private void Paint()
    {
        double width = body.ActualWidth;
        if (width <= 0) return;
        double thick = Thickness + (ActiveThickness - Thickness) * a;
        track.Height = thick;
        track.Width = width;
        double length = Math.Max(1, width);
        double along = 1 + s / length;
        double across = 1 - .22 * Clamp(s / MaxStretch, -1, 1);
        bool atEnd = side > 0;
        stretch.CenterX = atEnd ? 0 : width;
        stretch.CenterY = thick / 2;
        stretch.ScaleX = along;
        stretch.ScaleY = across;
        double radius = thick / 2;
        trackClip.Rect = new Rect(0, 0, width, thick);
        trackClip.RadiusX = trackClip.RadiusY = radius;
        double fill = Clamp(p, 0, 1) * width;
        rangeClip.Rect = new Rect(0, 0, fill, thick);
        rangeClip.RadiusX = rangeClip.RadiusY = Math.Min(radius, fill / 2);
        body.Opacity = slider.IsEnabled ? Rest() : .45;
    }

    private sealed class AlphaConverter : IValueConverter
    {
        internal static readonly AlphaConverter Instance = new AlphaConverter();
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            var color = (Color)value;
            return Color.FromArgb((byte)Math.Round(color.A * (double)parameter), color.R, color.G, color.B);
        }
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
