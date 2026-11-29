using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Threading.Tasks;

internal enum IconKind { Terminal, FolderOpen, MonitorCheck, Connect, Delete, Copy, Discord, Play, FolderInput, SlidersHorizontal, ApplySpinner, Plus }

internal sealed partial class Launcher
{
    private ActionIcon applyMonitor, applySpinner;

    private void InitializeActionIcons()
    {
        SetButtonIcon("Home", IconKind.Terminal, 19);
        SetButtonIcon("Plugins", IconKind.Connect, 19);
        SetButtonIcon("Settings", IconKind.SlidersHorizontal, 19);
        SetButtonIcon("Clear", IconKind.Delete, 17);
        SetButtonIcon("Copy", IconKind.Copy, 17);
        SetButtonIcon("Send", IconKind.Play, 18);
        SetButtonIcon("Browse", IconKind.FolderInput, 18);
        var plus = CreateActionIcon(IconKind.Plus, 17, "Text");
        View<ContentControl>("ImportPluginIcon").Content = plus;
        WireActionIcon(View<Button>("ImportPlugin"), plus);

        applyMonitor = CreateActionIcon(IconKind.MonitorCheck, 18, "PrimaryText");
        applySpinner = CreateActionIcon(IconKind.ApplySpinner, 24, "PrimaryText");
        applySpinner.IsVisibleChanged += (s, e) => UpdateApplySpinner();
        window.StateChanged += (s, e) => UpdateApplySpinner();
        View<ContentControl>("ApplyIcon").Content = applyMonitor;
        WireActionIcon(View<Button>("Apply"), applyMonitor);

        var terminal = CreateActionIcon(IconKind.Terminal, 19, "AccentInk");
        View<ContentControl>("CommandIcon").Content = terminal;
        WireActionIcon(input, terminal);
    }

    private readonly System.Diagnostics.Stopwatch chipClock = new System.Diagnostics.Stopwatch();
    private sealed class ApplyFill : DoubleAnimationBase
    {
        internal static double Fraction(double seconds) { return seconds / (seconds + 4.0); }
        protected override Freezable CreateInstanceCore() { return new ApplyFill(); }
        protected override double GetCurrentValueCore(double origin, double destination, AnimationClock clock)
        { return Fraction(clock.CurrentTime.GetValueOrDefault().TotalSeconds); }
    }

    private void PaintCallChip(string name, bool done)
    {
        foreach (ListBoxItem item in targets.Items)
        {
            if (item.Uid != name) continue;
            item.ApplyTemplate();
            var wash = item.Template.FindName("ChipWash", item) as Border;
            if (wash == null) return;
            var zoom = new ScaleTransform();
            wash.RenderTransform = zoom;


            zoom.ScaleX = done ? 1 : .9;
            zoom.ScaleY = 1;
            wash.Opacity = done ? .14 : .10;
            wash.SetResourceReference(Border.BackgroundProperty, done ? "Good" : "Text");
            if (!SystemParameters.ClientAreaAnimation) { if(done) wash.Opacity=0; return; }
            if (!done) { chipClock.Restart(); zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new ApplyFill { Duration = Duration.Forever }); }
            else
            {
                zoom.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(ApplyFill.Fraction(chipClock.Elapsed.TotalSeconds),1,TimeSpan.FromMilliseconds(200)));
                zoom.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(400)) { BeginTime=TimeSpan.FromMilliseconds(200), DecelerationRatio=.8 });
            }
        }
    }

    private async Task InApplyWorkflow(Func<Task> work)
    {
        string edition = selectedEdition;
        bool started = false;
        await InWorkflow(async () =>
        {
            var host = View<ContentControl>("ApplyIcon");
            host.Content = applySpinner;
            started = true;
            try { PaintCallChip(edition,false); await work(); }
            finally
            {
                motion.Cancel(applySpinner);
                host.Content = applyMonitor;
            }
        });
        if (!started) return;
        if (statusKey == "Applied" || statusKey == "DoneWarning") PaintCallChip(edition,true);
        else foreach (ListBoxItem item in targets.Items)
        {
            var wash = item.Template.FindName("ChipWash", item) as Border;
            if (item.Uid == edition && wash != null) wash.Opacity = 0;
        }
    }

    private void UpdateApplySpinner()
    {
        if (applySpinner.IsVisible && window.WindowState != WindowState.Minimized)
            motion.Play(applySpinner, 2000, p => applySpinner.Amount = p, linear: true, repeat: true);
        else
            motion.Cancel(applySpinner);
    }

    private void SetButtonIcon(string name, IconKind kind, double size)
    {
        var button = View<Button>(name);
        var icon = CreateActionIcon(kind, size, "Text");
        button.Content = icon;
        WireActionIcon(button, icon);
    }

    private static ActionIcon CreateActionIcon(IconKind kind, double size, string role)
    {
        var icon = new ActionIcon(kind, size, Brushes.White);
        icon.SetResourceReference(ActionIcon.InkProperty, role);
        return icon;
    }

    private void WireActionIcon(FrameworkElement host, ActionIcon icon)
    {
        IconKind kind = icon.Kind;
        bool held = kind == IconKind.Connect || kind == IconKind.Delete || kind == IconKind.Copy || kind == IconKind.Plus;
        Action<bool> moveSliders = active =>
        {
            double from = icon.Amount, to = active ? 1 : 0;
            motion.Play(icon, 650, p => icon.Amount = from + (to - from) * ActionIcon.SlidersSpring(p), linear: true);
        };
        Action enter = () =>
        {
            if (!host.IsEnabled || !SystemParameters.ClientAreaAnimation || window.WindowState == WindowState.Minimized) return;
            if (kind == IconKind.SlidersHorizontal) { moveSliders(true); return; }
            if (kind == IconKind.Terminal)
            {
                motion.Play(icon, 800, p => icon.Amount = .5 + .5 * Math.Cos(p * 2 * Math.PI), linear: true);
                return;
            }
            if (held)
            {
                double from = icon.Amount;
                motion.Play(icon, kind == IconKind.Copy ? 440 : 320,
                    p => icon.Amount = from + (1 - from) * ActionIcon.Spring(p, kind == IconKind.Copy), linear: true);
                return;
            }
            int duration = kind == IconKind.FolderOpen ? 600
                : kind == IconKind.Discord || kind == IconKind.MonitorCheck ? 400 : 500;
            motion.Play(icon, duration, p => icon.Amount = p, linear: true);
        };

        Action leave = () =>
        {
            if (kind == IconKind.SlidersHorizontal) { moveSliders(false); return; }
            motion.Cancel(icon);
            double from = icon.Amount;
            if (held) motion.Play(icon, 230, p => icon.Amount = from * (1 - p));
            else if (kind != IconKind.MonitorCheck && kind != IconKind.Terminal && from > 0 && from < 1)
                motion.Play(icon, 120, p => icon.Amount = from + (1 - from) * p);
            else icon.Amount = 1;
        };

        host.MouseEnter += (s, e) => { if (host != input || !input.IsKeyboardFocused) enter(); };
        host.MouseLeave += (s, e) => { if (host != input || !input.IsKeyboardFocused) leave(); };
        if (host == input)
            input.IsKeyboardFocusWithinChanged += (s, e) =>
            {
                if (input.IsKeyboardFocusWithin) enter();
                else if (!input.IsMouseOver) leave();
            };
        host.IsVisibleChanged += (s, e) =>
        {
            if (!host.IsVisible) { motion.Cancel(icon); icon.Amount = held || kind == IconKind.SlidersHorizontal ? 0 : 1; }
        };
        host.Unloaded += (s, e) => motion.Cancel(icon);
    }
}

internal sealed class ActionIcon : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        "Ink", typeof(Brush), typeof(ActionIcon), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public IconKind Kind { get; private set; }
    private double amount;
    private Pen pen;
    private static readonly double[] FolderAngles = { 0, -8, 6, -4, 0 };
    private static readonly double[] DiscordX = { 0, -2, 2, -2, 2, 0 };
    private static readonly double[] PlayX = { 0, -1, 2, 0 };
    private static readonly double[] PlayAngle = { 0, -10, 0, 0 };
    private static readonly double[] PlayTimes = { 0, .2, .5, 1 };
    private static readonly double[] ArrowPositions = { 0, 2, 0 };
    private static readonly double[] ArrowTimes = { 0, .4, 1 };
    private static readonly Geometry FolderOpen = Parse("m6 14 1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2");
    private static readonly Geometry TerminalChevron = Parse("M4 17 L10 11 4 5");
    private static readonly Geometry FolderInput = Parse("M2 9V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H20a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2v-1");
    private static readonly Geometry FolderArrow = Parse("M2 13h10 m-3 3 3-3-3-3");
    private static readonly Geometry Socket = Parse("M6.3 20.3a2.4 2.4 0 0 0 3.4 0L12 18l-6-6-2.3 2.3a2.4 2.4 0 0 0 0 3.4Z");
    private static readonly Geometry Plug = Parse("m12 6 6 6 2.3-2.3a2.4 2.4 0 0 0 0-3.4l-2.6-2.6a2.4 2.4 0 0 0-3.4 0Z");
    private static readonly Geometry Lid = Parse("M3 6h18 M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2");
    private static readonly Geometry Bin = Parse("M19 8v12c0 1-1 2-2 2H7c-1 0-2-1-2-2V8");
    private static readonly Geometry BackPage = Parse("M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2");
    private static readonly Geometry PlayTriangle = Parse("M6 3 L20 12 6 21 Z");
    private static readonly KeySpline SpinnerEasing = new KeySpline(.36, .6, .31, 1);
    private static readonly Geometry Discord = Parse(
        "M17.54,34.22A47.42,47.42,0,0,1,14.68,38C7.3,37.79,4.5,33,4.5,33A44.83,44.83,0,0,1,9.31,13.48,16.47,16.47,0,0,1,18.69,10l1,2.31 " +
        "M17.85,22.67a3.48,3.48,0,0,0-3.37,3.9,3.38,3.38,0,0,0,3.31,3.22,3.53,3.53,0,0,0,3.43-3.9A3.45,3.45,0,0,0,17.85,22.67Z " +
        "M12.2,14.37a28.19,28.19,0,0,1,8.16-2.18A23.26,23.26,0,0,1,24,12a23.26,23.26,0,0,1,3.64.21,28.19,28.19,0,0,1,8.16,2.18m-7.47-2.09l1-2.31a16.47,16.47,0,0,1,9.38,3.51A44.83,44.83,0,0,1,43.5,33S40.7,37.79,33.32,38a47.42,47.42,0,0,1-2.86-3.81 " +
        "M36.92,31.29a29.63,29.63,0,0,1-8.64,3.49,21.25,21.25,0,0,1-4.28.4h0a21.25,21.25,0,0,1-4.28-.4,29.63,29.63,0,0,1-8.64-3.49 " +
        "M30.15,22.67a3.48,3.48,0,0,1,3.37,3.9,3.38,3.38,0,0,1-3.31,3.22,3.53,3.53,0,0,1-3.43-3.9A3.45,3.45,0,0,1,30.15,22.67Z");

    public ActionIcon(IconKind kind, double size, Brush ink)
    {
        Kind = kind;
        Width = Height = size;
        FlowDirection = FlowDirection.LeftToRight;
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;
        RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
        SetValue(InkProperty, ink);
        amount = kind == IconKind.Connect || kind == IconKind.Copy || kind == IconKind.Delete || kind == IconKind.SlidersHorizontal || kind == IconKind.Plus ? 0 : 1;
    }

    public double Amount
    {
        get { return amount; }
        set
        {
            if (amount == value) return;
            amount = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var brush = (Brush)GetValue(InkProperty);
        if (pen == null || !ReferenceEquals(pen.Brush, brush)) pen = Stroke(brush, Kind == IconKind.Discord ? 3 : 2);
        double box = Kind == IconKind.Discord ? 44 : 24;
        double scale = Math.Min(ActualWidth, ActualHeight) / box;
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - box * scale) / 2, (ActualHeight - box * scale) / 2));
        double p = amount;
        switch (Kind)
        {
            case IconKind.Plus:
                dc.PushTransform(new RotateTransform(180 * p, 12, 12));
                Line(dc, 5, 12, 19, 12);
                Line(dc, 12, 5, 12, 19);
                dc.Pop();
                break;
            case IconKind.Terminal:
                dc.DrawGeometry(null, pen, TerminalChevron);
                dc.PushOpacity(p);
                Line(dc, 12, 19, 20, 19);
                dc.Pop();
                break;
            case IconKind.FolderOpen:
                dc.PushTransform(new RotateTransform(Keyframe(FolderAngles, p), 12, 12));
                dc.DrawGeometry(null, pen, FolderOpen);
                dc.Pop();
                break;
            case IconKind.MonitorCheck:
                dc.DrawRoundedRectangle(null, pen, new Rect(2, 3, 20, 14), 2, 2);
                Line(dc, 12, 17, 12, 21);
                Line(dc, 8, 21, 16, 21);
                double check = Ease(p);
                if (check > 0)
                {
                    dc.PushOpacity(check);
                    double corner = Math.Min(check * 3, 1);
                    Line(dc, 9, 10, 9 + 2 * corner, 10 + 2 * corner);
                    if (check > 1.0 / 3)
                    {
                        double end = (3 * check - 1) * 2;
                        Line(dc, 11, 12, 11 + end, 12 - end);
                    }
                    dc.Pop();
                }
                break;
            case IconKind.Connect:
                Line(dc, 19 - 2 * p, 5 + 2 * p, 22, 2);
                Line(dc, 2, 22, 5 + 3 * p, 19 - 3 * p);
                DrawShift(dc, Socket, 3 * p, -3 * p);
                DrawShift(dc, Plug, -3 * p, 3 * p);
                Pin(dc, 7.5, 13.5, p);
                Pin(dc, 10.5, 16.5, p);
                break;
            case IconKind.Delete:
                DrawShift(dc, Lid, 0, -1.1 * p);
                DrawShift(dc, Bin, 0, p);
                Line(dc, 10, 11 + .5 * p, 10, 17 + .5 * p);
                Line(dc, 14, 11 + .5 * p, 14, 17 + .5 * p);
                break;
            case IconKind.Copy:
                dc.DrawRoundedRectangle(null, pen, new Rect(8 - 3 * p, 8 - 3 * p, 14, 14), 2, 2);
                DrawShift(dc, BackPage, 3 * p, 3 * p);
                break;
            case IconKind.Discord:
                dc.PushTransform(new TranslateTransform(Keyframe(DiscordX, p), 0));
                dc.DrawGeometry(null, pen, Discord);
                dc.Pop();
                break;
            case IconKind.Play:
                dc.PushTransform(new TranslateTransform(Keyframe(PlayX, p, PlayTimes), 0));
                dc.PushTransform(new RotateTransform(Keyframe(PlayAngle, p, PlayTimes), 12, 12));
                dc.DrawGeometry(null, pen, PlayTriangle);
                dc.Pop();
                dc.Pop();
                break;
            case IconKind.ApplySpinner:
                for (int i = 0; i < 4; i++)
                {
                    double phase = (p + i * .25) % 1 * 4;
                    int part = (int)phase;
                    double eased = SpinnerEasing.GetSplineProgress(phase - part);
                    double x = part == 0 ? 4 : part == 3 ? 20 : 4 + 8 * (part - 1 + eased);
                    double radius = part == 0 ? 3 * eased : part == 3 ? 3 * (1 - eased) : 3;
                    if (radius > 0) dc.DrawEllipse(brush, null, new Point(x, 12), radius, radius);
                }
                break;
            case IconKind.SlidersHorizontal:
                Line(dc, 21, 4, 14 - 4 * p, 4);
                Line(dc, 10 - 5 * p, 4, 3, 4);
                Line(dc, 21, 12, 12 + 6 * p, 12);
                Line(dc, 8 + 5 * p, 12, 3, 12);
                Line(dc, 3, 20, 12 - 8 * p, 20);
                Line(dc, 16 - 8 * p, 20, 21, 20);
                Line(dc, 14 - 5 * p, 2, 14 - 5 * p, 6);
                Line(dc, 8 + 6 * p, 10, 8 + 6 * p, 14);
                Line(dc, 16 - 8 * p, 18, 16 - 8 * p, 22);
                break;
            case IconKind.FolderInput:
                dc.DrawGeometry(null, pen, FolderInput);
                DrawShift(dc, FolderArrow, Keyframe(ArrowPositions, p, ArrowTimes), 0);
                break;
        }
        dc.Pop();
    }

    private void Pin(DrawingContext dc, double x, double y, double p)
    {
        double start = 2.93 * p, end = start + 2.5 - 2.4 * p;
        Line(dc, x + start, y - start, x + end, y - end);
    }

    private void DrawShift(DrawingContext dc, Geometry geometry, double x, double y)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        dc.DrawGeometry(null, pen, geometry);
        dc.Pop();
    }

    private void Line(DrawingContext dc, double x1, double y1, double x2, double y2)
    {
        dc.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
    }

    private static Pen Stroke(Brush brush, double width)
    {
        return new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round };
    }

    private static Geometry Parse(string text)
    {
        var geometry = Geometry.Parse(text);
        geometry.Freeze();
        return geometry;
    }

    private static double Keyframe(double[] values, double progress, double[] times = null)
    {
        for (int i = 1; i < values.Length; i++)
        {
            double end = times == null ? i / (double)(values.Length - 1) : times[i];
            if (progress > end) continue;
            double start = times == null ? (i - 1) / (double)(values.Length - 1) : times[i - 1];
            return values[i - 1] + (values[i] - values[i - 1]) * Ease((progress - start) / (end - start));
        }
        return values[values.Length - 1];
    }

    private static double Ease(double p) { return p * p * (3 - 2 * p); }

    public static double SlidersSpring(double progress)
    {
        if (progress >= 1) return 1;
        // Solution of the spring with stiffness 100, damping 12 and mass 0.4.
        double time = .65 * progress;
        return 1 - Math.Exp(-15 * time) * (Math.Cos(5 * time) + 3 * Math.Sin(5 * time));
    }

    public static double Spring(double progress, bool copy)
    {
        if (progress >= 1) return 1;
        double time = progress * (copy ? .44 : .32);
        double decay = copy ? 8.5 : 15;
        double frequency = Math.Sqrt((copy ? 160 : 500) - decay * decay);
        return 1 - Math.Exp(-decay * time) * (Math.Cos(frequency * time) + decay / frequency * Math.Sin(frequency * time));
    }
}
