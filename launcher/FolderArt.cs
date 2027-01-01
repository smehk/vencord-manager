using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

// Native WPF port of the folder card by Cobp (uiverse.io/Cobp/mighty-pig-13, MIT, see THIRD_PARTY_NOTICES.md).
// Sizes, colors, angles, the 1500 px perspective and the 300 ms "ease" curve follow the original CSS.
internal sealed class FolderArt : FrameworkElement
{
    private const double Perspective = 1500, OffsetX = 24, OffsetY = 22;
    internal const int Duration = 300;

    public static readonly DependencyProperty OpenProperty = DependencyProperty.Register(
        "Open", typeof(double), typeof(FolderArt), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Point[][] Back = {
        Rounded(0, 0, 240, 160, 0, 16, 16, 16), Rounded(0, -14.4, 80, 16, 16, 16, 0, 0),
        new[] { new Point(75.5, -9.4), new Point(83.5, 1), new Point(75.5, 1) } }; // Clockwise like the rest, or overlaps cancel out.
    private static readonly Point[][] Sheet = { Rounded(4, 4, 232, 152, 16, 16, 16, 16) };
    private static readonly Point[][] Front = {
        Rounded(0, 4, 240, 156, 16, 0, 16, 16), Rounded(94, -10.44, 146, 16, 16, 16, 0, 0),
        new[] { new Point(98, -4.32), new Point(98, 6), new Point(92, 6) } };
    private static readonly Brush BackBrush = Solid(0xD9, 0x77, 0x06);
    private static readonly Brush[] SheetBrushes = { Solid(0xA1, 0xA1, 0xAA), Solid(0xD4, 0xD4, 0xD8), Solid(0xE4, 0xE4, 0xE7) };
    private static readonly double[] SheetAngles = { 20, 30, 38 };

    public FolderArt()
    {
        Width = 240 + 2 * OffsetX;
        Height = 160 + 2 * OffsetY;
        FlowDirection = FlowDirection.LeftToRight;
        IsHitTestVisible = false;
    }

    public void Animate(bool open, bool animate = true)
    {
        double target = open ? 1 : 0;
        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            BeginAnimation(OpenProperty, null);
            SetValue(OpenProperty, target);
            return;
        }
        var animation = new DoubleAnimationUsingKeyFrames();
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(target,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Duration)), new KeySpline(.25, .1, .25, 1)));
        BeginAnimation(OpenProperty, animation);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double open = (double)GetValue(OpenProperty);
        dc.PushTransform(new TranslateTransform(OffsetX, OffsetY));
        dc.DrawGeometry(BackBrush, null, Tilt(Back, 160, 0, 0));
        for (int i = 0; i < SheetAngles.Length; i++)
            dc.DrawGeometry(SheetBrushes[i], null, Tilt(Sheet, 156, SheetAngles[i] * open, 0));
        // The open cover darkens towards the bottom, like the inset shadow of the original.
        var cover = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        cover.GradientStops.Add(new GradientStop(Color.FromRgb(0xFB, 0xBF, 0x24), 0));
        cover.GradientStops.Add(new GradientStop(Color.FromRgb(0xF7, 0xA9, 0x14), .7));
        cover.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(0xF5 - 20 * open), (byte)(0x9E - 28 * open), (byte)(0x0B - 4 * open)), 1));
        dc.DrawGeometry(cover, null, Tilt(Front, 160, 46 * open, open));
        dc.Pop();
    }

    // CSS rotateX(-angle) around the bottom edge, seen from the center of the 240 × 160 folder.
    private static Geometry Tilt(Point[][] figures, double hinge, double degrees, double drop)
    {
        double angle = degrees * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle);
        var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var pen = geometry.Open())
            foreach (var figure in figures)
            {
                var points = figure.Select(point =>
                {
                    double height = hinge - point.Y - drop;
                    double scale = Perspective / (Perspective - height * sin);
                    return new Point(120 + (point.X - 120) * scale, 80 + (hinge - height * cos - 80) * scale);
                }).ToList();
                pen.BeginFigure(points[0], true, true);
                pen.PolyLineTo(points.Skip(1).ToList(), false, false);
            }
        geometry.Freeze();
        return geometry;
    }

    private static Point[] Rounded(double x, double y, double width, double height, double topLeft, double topRight, double bottomRight, double bottomLeft)
    {
        const int steps = 10;
        var corners = new[] {
            new { X = x + topLeft, Y = y + topLeft, R = topLeft, From = 180.0 },
            new { X = x + width - topRight, Y = y + topRight, R = topRight, From = 270.0 },
            new { X = x + width - bottomRight, Y = y + height - bottomRight, R = bottomRight, From = 0.0 },
            new { X = x + bottomLeft, Y = y + height - bottomLeft, R = bottomLeft, From = 90.0 } };
        return corners.SelectMany(corner => Enumerable.Range(0, corner.R == 0 ? 1 : steps + 1).Select(step =>
        {
            double turn = (corner.From + 90.0 * step / steps) * Math.PI / 180;
            return new Point(corner.X + corner.R * Math.Cos(turn), corner.Y + corner.R * Math.Sin(turn));
        })).ToArray();
    }

    private static Brush Solid(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
