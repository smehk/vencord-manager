using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed partial class Launcher
{
    private bool titleCustom, syncingTitle;
    private string titleValue = "";
    private int titleStyle, titleSize = 24;
    private ConsoleBackdrop titlePreview;
    private readonly string profileTitle = new System.IO.DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).Name;
    private Color? wordmarkColor;
    private Grid wordmark;
    private TextBlock wordmarkText;
    private ConsoleBackdrop titleEffect;
    private ColorPicker colorPicker;
    private static readonly string[] TitleSwatchColors = { "#FFFFFF", "#FF6B81", "#FF9F5A", "#FFD166", "#7DE3A0",
        "#4CD4D0", "#5AB0FF", "#8B7CFF", "#D67BFF", "#FF7AC6" };

    private void InitializeWordmark()
    {
        wordmark = new Grid { Height = 35, Background = Brushes.Transparent };
        wordmarkText = new TextBlock { Text = "Vencord manager", FontSize = 24, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center };
        wordmark.Children.Add(wordmarkText);
        AutomationProperties.SetName(wordmark, wordmarkText.Text);
        View<ContentControl>("WordmarkHost").Content = wordmark;
        titleEffect = new ConsoleBackdrop();
        AttachConsoleBackdrop(wordmark, titleEffect, true);
        wordmark.MouseEnter += (s, e) => RefreshTitleEffect();
        wordmark.MouseLeave += (s, e) => RefreshTitleEffect();
        colorPicker = new ColorPicker(window);
        View<Button>("TitleColorButton").Click += (s, e) => colorPicker.Open(View<Button>("TitleColorButton"), T("WordmarkColor"),
            TitleTint(), color => { wordmarkColor = color; ApplyWordmarkColor(); }, SavePreferences);
        View<Button>("TitleColorReset").Click += (s, e) => ChooseTitleColor(null);
        foreach (string value in TitleSwatchColors)
        {
            Color tint = ParseColor(value);
            var swatch = new Button { Width = 30, Height = 30, MinHeight = 30, Padding = new Thickness(0), Style = (Style)window.Resources["Round"],
                Content = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Fill = new SolidColorBrush(tint), StrokeThickness = 0 }, ToolTip = value };
            AutomationProperties.SetName(swatch, value);
            swatch.Click += (s, e) => ChooseTitleColor(tint);
            View<WrapPanel>("TitleSwatches").Children.Add(swatch);
        }
        ApplyWordmarkColor();
        var preview = View<Grid>("TitlePreview");
        titlePreview = new ConsoleBackdrop();
        AttachConsoleBackdrop(preview,titlePreview,true);
        var mode=View<ComboBox>("TitleMode");
        var effect=View<ComboBox>("TitleStyle");
        var input=View<TextBox>("TitleInput");
        var slider=View<Slider>("TitleSize");
        ElasticSlider.Apply(slider, "Accent");
        effect.ItemsSource=new[]{"Particle Text","ASCII Text","Magnet Letters","Glitch Text","Liquid Ripple","Elastic Mesh"};
        effect.SelectedIndex=titleStyle;
        input.Text=titleValue;
        slider.Value=titleSize;
        mode.SelectionChanged += (s,e) => { if(syncingTitle) return; titleCustom=mode.SelectedIndex==1; RefreshTitleEffect(); SavePreferences(); };
        effect.SelectionChanged += (s,e) => { titleStyle=effect.SelectedIndex; RefreshTitleEffect(); SavePreferences(); };
        input.TextChanged += (s,e) => { titleValue=input.Text; RefreshTitleEffect(); };
        input.LostKeyboardFocus += (s,e) => SavePreferences();
        slider.ValueChanged += (s,e) => { titleSize=(int)slider.Value; RefreshTitleEffect(); };
        slider.LostMouseCapture += (s,e) => SavePreferences();
        slider.KeyUp += (s,e) => SavePreferences();
    }

    private void TranslateWordmark()
    {
        syncingTitle=true;
        View<TextBlock>("TitleHeading").Text=T("DisplayTitle");
        View<TextBox>("TitleInput").Tag=T("TitlePlaceholder");
        System.Windows.Automation.AutomationProperties.SetName(View<TextBox>("TitleInput"),T("DisplayTitle"));
        View<ComboBox>("TitleMode").ItemsSource=T("TitleModes").Split('|');
        View<ComboBox>("TitleMode").SelectedIndex=titleCustom?1:0;
        syncingTitle=false;
        RefreshTitleEffect();
        View<TextBlock>("TitleColorLabel").Text = T("WordmarkColor");
        AutomationProperties.SetName(View<Button>("TitleColorButton"), T("WordmarkColor"));
        View<Button>("TitleColorReset").Content = T("WordmarkReset");
    }

    private Color TitleTint()
    {
        return wordmarkColor ?? Color.FromRgb(241, 241, 243);
    }

    private void ChooseTitleColor(Color? color)
    {
        colorPicker.Close();
        if (wordmarkColor == color) return;
        wordmarkColor = color;
        ApplyWordmarkColor();
        SavePreferences();
    }

    private void ApplyWordmarkColor()
    {
        if (wordmarkColor.HasValue) wordmarkText.Foreground = new SolidColorBrush(wordmarkColor.Value);
        else wordmarkText.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        View<Border>("TitleColorChip").Background = new SolidColorBrush(TitleTint());
        View<TextBlock>("TitleColorHex").Text = AccentHex(TitleTint());
        View<Button>("TitleColorReset").IsEnabled = wordmarkColor.HasValue;
        foreach (Button swatch in View<WrapPanel>("TitleSwatches").Children)
        {
            var dot = (System.Windows.Shapes.Ellipse)swatch.Content;
            bool selected = wordmarkColor.HasValue && ((SolidColorBrush)dot.Fill).Color == wordmarkColor.Value;
            dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Text");
            dot.StrokeThickness = selected ? 2.5 : 0;
            dot.Width = dot.Height = selected ? 25 : 20;
            AutomationProperties.SetItemStatus(swatch, selected ? T("AccentActive") : "");
        }
        RefreshTitleEffect();
    }

    private void RefreshTitleEffect()
    {
        if (titleEffect == null) return;
        string text=titleCustom && !String.IsNullOrWhiteSpace(titleValue) ? titleValue.Trim() : profileTitle;
        wordmark.Height = titleSize + 16;
        wordmarkText.Text=text;
        wordmarkText.Visibility=Visibility.Hidden;
        AutomationProperties.SetName(wordmark,text);
        View<TextBox>("TitleInput").IsEnabled=titleCustom;
        View<TextBlock>("TitleSizeLabel").Text=T("TitleSize")+" · "+titleSize;
        Color tint=TitleTint();
        titleEffect.SetTitle(titleStyle,text,titleSize,tint);
        if(titlePreview!=null) titlePreview.SetTitle(titleStyle,text,titleSize,tint);
    }
}