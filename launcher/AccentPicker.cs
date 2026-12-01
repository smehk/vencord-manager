using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

internal sealed partial class Launcher
{
    private static readonly Color AccentBlack = ParseColor("#09090B");
    private static readonly Color NeutralGray = ParseColor("#71717A");
    private static readonly Color NeutralWhite = ParseColor("#F4F4F5");
    private const double SpectrumSaturation = .76;
    private const double SpectrumLightness = .53;
    private bool useSilverAccent = true;
    private bool syncingAccentSliders;
    private double accentSaturation = SpectrumSaturation;
    private Color customAccent = AccentFromHue(224);
    private DispatcherTimer accentSaveTimer;

    private Color CurrentAccent()
    {
        return useSilverAccent ? ParseColor("#E4E4E7") : customAccent;
    }

    internal static string AccentHex(Color color)
    {
        return String.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
    }

    internal static bool TryAccentHex(string value, out Color color)
    {
        string digits = value.Trim();
        if (digits.StartsWith("#", StringComparison.Ordinal)) digits = digits.Substring(1);
        int rgb;
        color = default(Color);
        if (digits.Length != 6 || !Int32.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb))
            return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private void LoadAccent(string value)
    {
        int legacy;
        if (Int32.TryParse(value, out legacy))
        {
            if (legacy < 0 || legacy >= LegacyAccentColors.Length - 1) return;
            value = LegacyAccentColors[legacy];
        }

        Color color;
        if (TryAccentHex(value, out color))
        {
            customAccent = color;
            useSilverAccent = false;
        }
    }

    private static LinearGradientBrush AccentGradient()
    {
        return new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5),
            ColorInterpolationMode = ColorInterpolationMode.SRgbLinearInterpolation };
    }

    private void InitializeAccentPicker()
    {
        var spectrum = AccentGradient();
        for (int hue = 0; hue <= 360; hue += 30)
            spectrum.GradientStops.Add(new GradientStop(AccentFromHue(hue), hue / 360.0));
        spectrum.Freeze();
        window.Resources["AccentSpectrum"] = spectrum;

        var hueSlider = View<Slider>("AccentSlider");
        var brightness = View<Slider>("AccentBrightness");
        var hex = View<TextBox>("AccentHexValue");
        hueSlider.Value = 224;
        SyncAccentSliders();

        accentSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        accentSaveTimer.Tick += (s, e) => FlushAccentPreference();
        window.Closed += (s, e) => FlushAccentPreference();
        hueSlider.ValueChanged += (s, e) =>
        {
            if (syncingAccentSliders) return;
            if (accentSaturation == 0)
            {
                accentSaturation = SpectrumSaturation;
                syncingAccentSliders = true;
                brightness.Value = .5;
                syncingAccentSliders = false;
            }
            ChangeSliderAccent();
        };
        brightness.ValueChanged += (s, e) =>
        {
            if (!syncingAccentSliders) ChangeSliderAccent();
        };
        hex.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            CommitAccentHex();
            e.Handled = true;
        };
        hex.LostKeyboardFocus += (s, e) => CommitAccentHex();
        View<Button>("SilverAccentButton").Click += (s, e) =>
        {
            if (useSilverAccent) return;
            useSilverAccent = true;
            PaintAccent();
            UpdateAccentPreview(true);
            accentSaveTimer.Stop();
            SavePreferences();
        };
    }

    private void SyncAccentSliders()
    {
        var color = CurrentAccent();
        var hsl = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
        accentSaturation = useSilverAccent || hsl.GetSaturation() <= .06 ||
            (color.R == color.G && color.B >= color.R && color.B - color.R <= 9) ? 0 : hsl.GetSaturation();
        syncingAccentSliders = true;
        if (accentSaturation != 0) View<Slider>("AccentSlider").Value = hsl.GetHue();
        double light = hsl.GetBrightness();
        View<Slider>("AccentBrightness").Value = accentSaturation == 0
            ? BrightnessPosition(color.R, AccentBlack.R, NeutralGray.R, NeutralWhite.R)
            : BrightnessPosition(light, 0, SpectrumLightness, 1);
        syncingAccentSliders = false;
        UpdateBrightnessRamp();
    }

    private static double BrightnessPosition(double value, double low, double mid, double high)
    {
        return Math.Max(0, Math.Min(1, value <= mid
            ? .5 * (value - low) / (mid - low)
            : .5 + .5 * (value - mid) / (high - mid)));
    }

    private Color BrightnessMidpoint()
    {
        return accentSaturation == 0 ? NeutralGray : AccentFromHue(View<Slider>("AccentSlider").Value);
    }

    private void UpdateBrightnessRamp()
    {
        Color mid = BrightnessMidpoint();
        Color high = accentSaturation == 0 ? NeutralWhite : Colors.White;
        var old = window.Resources["AccentBrightnessRamp"] as LinearGradientBrush;
        if (old != null && old.GradientStops[1].Color == mid && old.GradientStops[2].Color == high) return;
        var ramp = AccentGradient();
        ramp.GradientStops.Add(new GradientStop(AccentBlack, 0));
        ramp.GradientStops.Add(new GradientStop(mid, .5));
        ramp.GradientStops.Add(new GradientStop(high, 1));
        ramp.Freeze();
        window.Resources["AccentBrightnessRamp"] = ramp;
    }

    private void ChangeSliderAccent()
    {
        double level = View<Slider>("AccentBrightness").Value;
        Color mid = BrightnessMidpoint();
        Color high = accentSaturation == 0 ? NeutralWhite : Colors.White;
        customAccent = level <= .5 ? Mix(AccentBlack, mid, level * 2) : Mix(mid, high, level * 2 - 1);
        useSilverAccent = false;
        UpdateBrightnessRamp();
        PaintAccent();
        UpdateAccentPreview(true);
        accentSaveTimer.Stop();
        accentSaveTimer.Start();
    }

    private void CommitAccentHex()
    {
        string value = View<TextBox>("AccentHexValue").Text;
        Color color;
        if (TryAccentHex(value, out color) && color != CurrentAccent())
        {
            customAccent = color;
            useSilverAccent = false;
            SyncAccentSliders();
            PaintAccent();
            accentSaveTimer.Stop();
            SavePreferences();
        }
        UpdateAccentPreview(true);
    }

    private void FlushAccentPreference()
    {
        if (!accentSaveTimer.IsEnabled) return;
        accentSaveTimer.Stop();
        SavePreferences();
    }

    // One size and one selection mark for every row of ready-made colors.
    private void AddSwatch(string panel, Color tint, Action<Color> choose)
    {
        string name = AccentHex(tint);
        var button = new Button { Uid = "Quiet", Width = 28, Height = 28, MinHeight = 28, Padding = new Thickness(0), ToolTip = name,
            Style = (Style)window.Resources["Round"], Content = new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(tint) } };
        AutomationProperties.SetName(button, name);
        button.Click += (s, e) => choose(tint);
        View<WrapPanel>(panel).Children.Add(button);
    }

    private void MarkSwatches(string panel, Color? chosen)
    {
        foreach (Button button in View<WrapPanel>(panel).Children)
        {
            var dot = (System.Windows.Shapes.Ellipse)button.Content;
            bool selected = chosen.HasValue && ((SolidColorBrush)dot.Fill).Color == chosen.Value;
            dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Text");
            dot.StrokeThickness = selected ? 2 : 0;
            dot.Width = dot.Height = selected ? 24 : 16;
            AutomationProperties.SetItemStatus(button, selected ? T("AccentActive") : "");
        }
    }

    private void TranslateAccentPicker()
    {
        var silver = View<Button>("SilverAccentButton");
        silver.ToolTip = T("SilverAccentLabel");
        AutomationProperties.SetName(silver, T("SilverAccentLabel"));
        AutomationProperties.SetName(View<Slider>("AccentSlider"), T("AccentTitle"));
        var brightness = View<Slider>("AccentBrightness");
        brightness.ToolTip = T("AccentBrightness");
        AutomationProperties.SetName(brightness, T("AccentBrightness"));
        var hex = View<TextBox>("AccentHexValue");
        hex.ToolTip = T("AccentHex");
        AutomationProperties.SetName(hex, T("AccentHex"));
        UpdateAccentPreview();
    }

    private void UpdateAccentPreview(bool force = false)
    {
        if (useSilverAccent && accentSaveTimer != null) SyncAccentSliders();
        var hex = View<TextBox>("AccentHexValue");
        if (force || !hex.IsKeyboardFocusWithin) hex.Text = AccentHex(CurrentAccent());
        AutomationProperties.SetItemStatus(View<Button>("SilverAccentButton"), useSilverAccent ? T("AccentActive") : "");
    }

    private static Color AccentFromHue(double hue)
    {
        double chroma = (1 - Math.Abs(2 * SpectrumLightness - 1)) * SpectrumSaturation;
        double section = hue % 360 / 60;
        double second = chroma * (1 - Math.Abs(section % 2 - 1));
        double low = SpectrumLightness - chroma / 2;
        double red = section < 1 || section >= 5 ? chroma : section < 2 || section >= 4 ? second : 0;
        double green = section >= 1 && section < 3 ? chroma : section < 1 || section < 4 && section >= 3 ? second : 0;
        double blue = section >= 3 && section < 5 ? chroma : section >= 2 && section < 3 || section >= 5 ? second : 0;
        return Color.FromRgb((byte)Math.Round(255 * (red + low)), (byte)Math.Round(255 * (green + low)),
            (byte)Math.Round(255 * (blue + low)));
    }
}