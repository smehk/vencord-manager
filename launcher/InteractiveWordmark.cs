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
    private Button wordmarkColorButton, wordmarkResetButton;

    private void InitializeWordmark(Panel settings)
    {
        wordmark = new Grid { Height = 35, Background = Brushes.Transparent };
        wordmarkText = new TextBlock { Text = "Vencord manager", FontSize = 24, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center };
        wordmark.Children.Add(wordmarkText);
        AutomationProperties.SetName(wordmark, wordmarkText.Text);
        View<ContentControl>("WordmarkHost").Content = wordmark;
        titleEffect = new ConsoleBackdrop();
        AttachConsoleBackdrop(wordmark, titleEffect);
        wordmark.MouseEnter += (s, e) => RefreshTitleEffect();
        wordmark.MouseLeave += (s, e) => RefreshTitleEffect();
        ApplyWordmarkColor();
        wordmarkColorButton = new Button { Style = (Style)window.Resources["Pill"], Margin = new Thickness(0, 0, 6, 0) };
        wordmarkResetButton = new Button { Style = (Style)window.Resources["Pill"] };
        wordmarkColorButton.Click += (s, e) =>
        {
            var color = SelectDisplayColor(wordmarkColor ?? Colors.White);
            if (!color.HasValue) return;
            wordmarkColor = color;
            ApplyWordmarkColor();
            SavePreferences();
        };
        wordmarkResetButton.Click += (s, e) =>
        {
            wordmarkColor = null;
            ApplyWordmarkColor();
            SavePreferences();
        };
        settings.Children.Add(wordmarkColorButton);
        settings.Children.Add(wordmarkResetButton);
        var preview = new Grid { Width=200, Height=50, Background=Brushes.Transparent };
        titlePreview = new ConsoleBackdrop();
        AttachConsoleBackdrop(preview,titlePreview);
        settings.Children.Add(preview);
        var mode=View<ComboBox>("TitleMode");
        var effect=View<ComboBox>("TitleStyle");
        var input=View<TextBox>("TitleInput");
        var slider=View<Slider>("TitleSize");
        ElasticSlider.Apply(slider, "Accent");
        effect.ItemsSource=new[]{"Particle Text","ASCII Text","Shuffle","Glitch Text","Tech Text","Elastic Mesh"};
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
        wordmarkResetButton.IsEnabled = wordmarkColor.HasValue;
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
        wordmarkColorButton.Content = T("WordmarkColor");
        wordmarkResetButton.Content = T("WordmarkReset");
    }

    private void ApplyWordmarkColor()
    {
        if (wordmarkColor.HasValue) wordmarkText.Foreground = new SolidColorBrush(wordmarkColor.Value);
        else wordmarkText.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        if (wordmarkResetButton != null) wordmarkResetButton.IsEnabled = wordmarkColor.HasValue;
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
        Color tint=wordmarkColor ?? Color.FromRgb(241,241,243);
        titleEffect.SetTitle(titleStyle,text,titleSize,tint);
        if(titlePreview!=null) titlePreview.SetTitle(titleStyle,text,titleSize,tint);
    }
}