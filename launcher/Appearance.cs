using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

internal sealed partial class Launcher
{
    private static readonly string[] LegacyAccentColors = {
        "#5865F2", "#7C5CFF", "#6366F1", "#38BDF8", "#06B6D4", "#14B8A6", "#10B981", "#34D399",
        "#84CC16", "#F59E0B", "#F97316", "#FB7185", "#EC4899", "#EF4444", "#E4E4E7" };
    private static readonly DependencyProperty ObservedProperty =
        DependencyProperty.RegisterAttached("Observed", typeof(bool), typeof(Launcher), new PropertyMetadata(false));
    private readonly Dictionary<Control, Action<bool>> visibleControls = new Dictionary<Control, Action<bool>>();
    private readonly UiMotion motion = new UiMotion();
    private readonly Dictionary<string, SolidColorBrush> paletteValues = new Dictionary<string, SolidColorBrush>();
    private string currentPage;
    private readonly object themeFrame = new object();
    private bool changingTheme;
    private bool watchingMotion;

    private void InitializeMotionPreference()
    {
        watchingMotion = true;
        SystemParameters.StaticPropertyChanged += MotionPreferenceChanged;
        window.Closed += (s, e) =>
        {
            watchingMotion = false;
            SystemParameters.StaticPropertyChanged -= MotionPreferenceChanged;
            motion.SetEnabled(false);
        };
        ApplyMotionPreference(SystemParameters.ClientAreaAnimation);
    }

    private void MotionPreferenceChanged(object sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != "ClientAreaAnimation") return;
        if (!window.Dispatcher.CheckAccess())
        {
            window.Dispatcher.BeginInvoke(new Action(() => MotionPreferenceChanged(sender, args)));
            return;
        }
        if (watchingMotion) ApplyMotionPreference(SystemParameters.ClientAreaAnimation);
    }

    private void ApplyMotionPreference(bool enabled)
    {
        window.Tag = enabled;
        motion.SetEnabled(enabled);
        foreach (var view in new[] { consoleArt, consolePreview, titleEffect, titlePreview })
            if (view != null) view.SetReducedMotion(!enabled);
        if (!enabled)
        {
            dropFolder.Animate(dropFolderShown, false);
            foreach (ListBoxItem item in targets.Items)
            {
                var wash = item.Template == null ? null : item.Template.FindName("ChipWash", item) as Border;
                var zoom = wash == null ? null : wash.RenderTransform as ScaleTransform;
                if (zoom == null || zoom.IsFrozen) continue;
                zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                wash.Opacity = 0;
            }
        }
        UpdateStatus();
        UpdateApplySpinner();
    }
    // Feedback, then elements that enter or leave.
    private const int QuickMotion = 150, CalmMotion = 220;

    private void PaintTheme()
    {
        ApplyPalette(ThemePalette(), false);
        UpdateAccentPreview();
    }

    private Dictionary<string, Color> ThemePalette()
    {
        var roles = "Base Rail Side Console Control Line Text Muted Focus Error Good Warning Selection CommandFrame CommandInset CommandWellEdge ToggleOff DevInk".Split(' ');
        var colors = "#101013 #0D0D10 #131316 #0B0B0E #1C1C21 #2E2E33 #F1F1F3 #A8A8B1 #ECECF0 #FF919C #83E1AC #F7C16A #515369 #222227 #111115 #33333C #313033 #F4F4F5".Split(' ');
        var palette = new Dictionary<string, Color>();
        for (int i = 0; i < roles.Length; i++) palette.Add(roles[i], ParseColor(colors[i]));
        palette.Add("SilverAccent", ParseColor("#E4E4E7"));
        palette.Add("DangerControl", Mix(palette["Control"], palette["Error"], .12));
        palette.Add("OutlineRest", ParseColor("#1AFFFFFF"));
        palette.Add("CommandText", Colors.White);
        palette.Add("ScrimFill", ParseColor("#A6000000"));
        palette.Add("OverlayFill", ParseColor("#EB0B0B0E"));
        foreach (var role in AccentPalette(palette["Control"])) palette.Add(role.Key, role.Value);
        return palette;
    }

    private void PaintAccent()
    {
        ApplyPalette(AccentPalette(BrushColor("Control")), false);
    }

    private Dictionary<string, Color> AccentPalette(Color backdrop)
    {
        Color color = CurrentAccent();
        Color black = ParseColor("#09090B");
        Color text = Contrast(color, black) >= Contrast(color, Colors.White) ? black : Colors.White;
        Color primary = Contrast(color, text) < 4.5
            ? Mix(color, text == Colors.White ? Colors.Black : Colors.White, .03) : color;
        Color ink = color;
        Color endpoint = Colors.White;
        for (int i = 0; i < 8 && Contrast(ink, backdrop) < 4.5; i++) ink = Mix(ink, endpoint, .20);
        return new Dictionary<string, Color>
        {
            { "Accent", color }, { "AccentInk", ink }, { "Primary", primary }, { "PrimaryText", text },
            { "AccentEdge", Color.FromArgb(165, color.R, color.G, color.B) }
        };
    }

    private void ApplyPalette(Dictionary<string, Color> palette, bool animate)
    {
        var changes = new List<KeyValuePair<SolidColorBrush, Color>>();
        foreach (var target in palette)
        {
            SolidColorBrush brush;
            if (!paletteValues.TryGetValue(target.Key, out brush))
            {
                paletteValues.Add(target.Key, brush = new SolidColorBrush(target.Value));
                // Binding keeps the shared rendering brush animatable when WPF seals templates.
                var resource = new SolidColorBrush();
                BindingOperations.SetBinding(resource, SolidColorBrush.ColorProperty, new Binding("Color") { Source = brush });
                window.Resources[target.Key] = resource;
                continue;
            }
            if (brush.Color != target.Value) changes.Add(new KeyValuePair<SolidColorBrush, Color>(brush, target.Value));
        }
        var start = new Color[changes.Count];
        for (int i = 0; i < changes.Count; i++) start[i] = changes[i].Key.Color;
        changingTheme = animate && changes.Count != 0;
        motion.Play(themeFrame, changingTheme ? 420 : 0, progress =>
        {
            for (int i = 0; i < changes.Count; i++)
                changes[i].Key.Color = Mix(start[i], changes[i].Value, progress);
            foreach (var redraw in visibleControls.Values) redraw(false);
            PaintCommandFocus();
            if (progress == 1) changingTheme = false;
        });
    }

    private Color BrushColor(string key)
    {
        return paletteValues[key].Color;
    }

    private static Color ParseColor(string value) { return (Color)ColorConverter.ConvertFromString(value); }

    private static double Contrast(Color first, Color second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }

    private static double Luminance(Color value)
    {
        return .2126 * Channel(value.R) + .7152 * Channel(value.G) + .0722 * Channel(value.B);
    }

    private static double Channel(byte channel)
    {
        double value = channel / 255.0;
        return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }

    private static Color Mix(Color first, Color second, double progress)
    {
        return Color.FromArgb(
            (byte)(first.A + (second.A - first.A) * progress),
            (byte)(first.R + (second.R - first.R) * progress),
            (byte)(first.G + (second.G - first.G) * progress),
            (byte)(first.B + (second.B - first.B) * progress));
    }

    private void ObserveControls(DependencyObject node)
    {
        var control = node as Control;
        if (control is Button || control is CheckBox || control is ListBoxItem) ObserveControl(control);
        foreach (object child in LogicalTreeHelper.GetChildren(node))
        {
            var element = child as DependencyObject;
            if (element != null) ObserveControls(element);
        }
    }

    private void ObserveControl(Control control)
    {
        if ((bool)control.GetValue(ObservedProperty)) return;
        control.SetValue(ObservedProperty, true);
        var check = control as CheckBox;
        var item = control as ListBoxItem;
        bool pressed = false;
        Border currentFace = null;
        bool onCard = false;
        SolidColorBrush background = null;
        Action<bool> repaint = animate =>
        {
            if (!control.IsLoaded) return;
            // A control inside a hidden page has no template yet: without this it stays unpainted until the pointer touches it.
            control.ApplyTemplate();
            if (control.Template == null) return;
            var face = control.Template.FindName(check == null ? "Face" : "Track", control) as Border;
            if (face == null) return;
            bool newFace = !ReferenceEquals(currentFace, face);
            if (newFace)
            {
                currentFace = face;
                onCard = IsOnCard(control);
                face.Background = background = new SolidColorBrush();
            }
            bool rail = control.Name == "Home" || control.Name == "Plugins" || control.Name == "Settings";
            bool main = control.Name == "Apply" || control.Name == "FullSetup" || control.Uid == "Primary";
            bool activeSilver = control.Name == "SilverAccentButton" && useSilverAccent;
            bool on = check != null && check.IsChecked == true;
            bool activeRail = rail && currentPage == control.Name;
            bool selected = item != null && item.IsSelected;
            Color tint = BrushColor("Accent");
            // Cards share the color of controls: there, controls sit one step higher so they stay visible.
            Color surface = control.Uid == "Quiet" ? Colors.Transparent : BrushColor(control.Name == "Uninject" ? "DangerControl" :
                check != null || onCard ? "ToggleOff" : "Control");
            bool hovered = control.IsMouseOver && control.IsEnabled;
            Color fill = main ? tint : on ? Mix(BrushColor("Base"), BrushColor("AccentInk"), .55) :
                selected || activeRail || activeSilver ? Mix(surface, tint, .18) : surface;

            bool down = pressed && control.IsEnabled;
            if (down || hovered)
            {
                Color endpoint = down ? Colors.Black : Colors.White;
                double strength = down ? .17 : .10;
                Color candidate = Mix(fill, endpoint, strength);
                if (main)
                {
                    Color ink = BrushColor("PrimaryText");
                    while (strength > .004 && Contrast(candidate, ink) < 4.5)
                    {
                        strength *= .5;
                        candidate = Mix(fill, endpoint, strength);
                    }
                    if (Contrast(candidate, ink) < 4.5) candidate = fill;
                }
                fill = candidate;
            }

            Color startFill = background.Color;
            var thumb = control.Template.FindName("Thumb", control) as Ellipse;
            if (thumb != null && (newFace || thumb.RenderTransform.IsFrozen))
            {
                thumb.RenderTransform = new TranslateTransform();
                thumb.Fill = new SolidColorBrush(BrushColor("Muted"));
            }
            var slide = thumb == null ? null : (TranslateTransform)thumb.RenderTransform;
            var knobBrush = thumb == null ? null : (SolidColorBrush)thumb.Fill;
            Color knobStart = knobBrush == null ? Colors.Transparent : knobBrush.Color;
            Color knobEnd = on ? tint : BrushColor("Muted");
            double startX = slide == null ? 0 : slide.X;
            double endX = on ? 20 : 0;
            motion.Play(control, animate && !newFace ? QuickMotion : 0, progress =>
            {
                background.Color = Mix(startFill, fill, progress);
                if (slide != null) slide.X = startX + (endX - startX) * progress;
                if (knobBrush != null) knobBrush.Color = Mix(knobStart, knobEnd, progress);
            });
        };
        control.Loaded += (s, e) => { visibleControls[control] = repaint; repaint(false); };
        control.Unloaded += (s, e) => { visibleControls.Remove(control); motion.Cancel(control); };
        control.MouseEnter += (s, e) => repaint(true);
        control.MouseLeave += (s, e) => { pressed = false; repaint(true); };
        control.PreviewMouseLeftButtonDown += (s, e) => { pressed = true; repaint(true); };
        control.PreviewMouseLeftButtonUp += (s, e) => { pressed = false; repaint(true); };
        control.PreviewKeyDown += (s, e) => { if (e.Key == Key.Space || e.Key == Key.Enter) { pressed = true; repaint(true); } };
        control.PreviewKeyUp += (s, e) => { if (pressed) { pressed = false; repaint(true); } };
        control.IsKeyboardFocusWithinChanged += (s, e) => { if (!control.IsKeyboardFocusWithin) pressed = false; repaint(true); };
        control.IsEnabledChanged += (s, e) => repaint(true);
        if (check != null)
        {
            check.Checked += (s, e) => repaint(true);
            check.Unchecked += (s, e) => repaint(true);
        }
        if (item != null)
        {
            item.Selected += (s, e) => repaint(true);
            item.Unselected += (s, e) => repaint(true);
        }
        if (control.IsLoaded)
        {
            visibleControls[control] = repaint;
            repaint(false);
        }
    }

    private bool IsOnCard(FrameworkElement element)
    {
        var card = window.Resources["Card"];
        for (DependencyObject node = element; node != null; node = LogicalTreeHelper.GetParent(node) ?? VisualTreeHelper.GetParent(node))
        {
            var border = node as Border;
            if (border != null && (ReferenceEquals(border.Style, card) || border.Uid == "Well")) return true;
            // A button placed inside a list row stands on that row.
            if (node is ListBoxItem && node != element) return true;
        }
        return false;
    }

    private void AnimatePage(string previous, string page, FrameworkElement view)
    {
        if (previous != null)
        {
            Action<bool> paint;
            if (visibleControls.TryGetValue(View<Button>(previous), out paint)) paint(true);
            if (visibleControls.TryGetValue(View<Button>(page), out paint)) paint(true);
            var slide = new TranslateTransform();
            view.RenderTransform = slide;
            motion.Play(view, QuickMotion, p => { view.Opacity = .85 + .15 * p; slide.Y = 6 * (1 - p); });
        }
    }

    private void SpinRefresh()
    {
        var icon = View<Path>("RefreshIcon");
        var turn = new RotateTransform();
        icon.RenderTransform = turn;
        motion.Play(icon, 420, p => turn.Angle = 360 * p);
    }

    private void SetStatusPulse(bool enabled)
    {
        var dot = View<Ellipse>("StatusDot");
        motion.Pulse(enabled, alpha => dot.Opacity = alpha);
    }
}

internal sealed class UiMotion
{
    private sealed class Frame
    {
        public long Start;
        public int Duration;
        public Action<double> Draw;
        public bool Linear;
        public bool Repeat;
    }

    private readonly Dictionary<object, Frame> frames = new Dictionary<object, Frame>();
    private readonly List<KeyValuePair<object, Frame>> pending = new List<KeyValuePair<object, Frame>>();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly DispatcherTimer timer;
    private Action<double> pulse;
    public bool Enabled { get; private set; }
    private long pulseStart;

    public UiMotion()
    {
        Enabled = SystemParameters.ClientAreaAnimation;
        timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += Tick;
    }

    public void SetEnabled(bool enabled)
    {
        if (Enabled == enabled) return;
        Enabled = enabled;
        if (enabled) return;
        var finish = new List<Frame>(frames.Values);
        frames.Clear();
        if (pulse != null) pulse(1);
        pulse = null;
        timer.Stop();
        foreach (var frame in finish) frame.Draw(1);
    }

    public void Play(object key, int duration, Action<double> draw, bool linear = false, bool repeat = false)
    {
        if (duration == 0 || !Enabled)
        {
            Cancel(key);
            draw(1);
            return;
        }
        frames[key] = new Frame { Start = clock.ElapsedMilliseconds, Duration = duration, Draw = draw, Linear = linear, Repeat = repeat };
        draw(0);
        if (!timer.IsEnabled) timer.Start();
    }

    public void Cancel(object key)
    {
        frames.Remove(key);
        StopAtRest();
    }

    public void Pulse(bool enabled, Action<double> draw)
    {
        if (!enabled || !Enabled)
        {
            pulse = null;
            draw(1);
            StopAtRest();
        }
        else if (pulse == null)
        {
            pulse = draw;
            pulseStart = clock.ElapsedMilliseconds;
            if (!timer.IsEnabled) timer.Start();
        }
    }

    private void Tick(object sender, EventArgs args)
    {
        long now = clock.ElapsedMilliseconds;
        pending.AddRange(frames);
        foreach (var item in pending)
        {
            Frame current;
            if (!frames.TryGetValue(item.Key, out current) || current != item.Value) continue;
            var frame = item.Value;
            double elapsed = (now - frame.Start) / (double)frame.Duration;
            double progress = frame.Repeat ? elapsed % 1 : Math.Min(1, elapsed);
            double remaining = 1 - progress;
            frame.Draw(frame.Linear ? progress : 1 - remaining * remaining * remaining);
            if (!frame.Repeat && progress == 1 && frames.TryGetValue(item.Key, out current) && current == frame) frames.Remove(item.Key);
        }
        pending.Clear();
        if (pulse != null) pulse(.75 + .25 * Math.Cos((now - pulseStart) * (2 * Math.PI / 1200)));
        StopAtRest();
    }

    private void StopAtRest()
    {
        if (frames.Count == 0 && pulse == null) timer.Stop();
    }
}
