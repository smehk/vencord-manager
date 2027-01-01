using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

internal sealed class ConsoleBackdrop : Grid
{
    private static bool loaderSet;
    private static byte[] html;
    // WebGPU only exists in secure contexts, so the scene is served from an intercepted HTTPS address, never the network.
    private const string SceneUri = "https://vcm.effects/scene.html";
    private readonly JavaScriptSerializer json = new JavaScriptSerializer();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private WebView2CompositionControl browser;
    private Window owner;
    private string configuration;
    private bool ready, failed;
    private int brightness = 100;
    private bool reducedMotion = !SystemParameters.ClientAreaAnimation;

    internal void SetReducedMotion(bool reduced)
    {
        if (reducedMotion == reduced) return;
        reducedMotion = reduced;
        if (!ready) return;
        try
        {
            Trim(false);
            browser.CoreWebView2.PostWebMessageAsJson(json.Serialize(new { reducedMotion }));
        }
        catch (InvalidOperationException error) { Trace.WriteLine(error); }
    }

    internal void SetBrightness(int percent)
    {
        brightness = percent;
        if (ready) browser.CoreWebView2.PostWebMessageAsJson(json.Serialize(new { brightness }));
    }
    // Room around the titles, so nothing that moves is cut off.
    private const int PullRoom = 20;
    private bool responsive;
    private int scene;
    private long lastPointer;
    private readonly TextBlock message = new TextBlock { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
    internal string FailureText { get; set; }
    internal string UnsupportedText { get; set; }
    // Decorative views keep their last frame at rest; let WebView2 trim their memory until the next interaction.
    private readonly DispatcherTimer idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(9) };
    private bool trimmed;
    private int recoveries;
    internal string LastProcessFailure { get; private set; }

    public ConsoleBackdrop()
    {
        IsHitTestVisible = false;
        FlowDirection = FlowDirection.LeftToRight;
        ClipToBounds = true;
        message.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        Children.Add(message);
        Loaded += (s, e) =>
        {
            owner = Window.GetWindow(this);
            if (owner != null) owner.StateChanged += OwnerChanged;
            Refresh();
        };
        Unloaded += (s, e) =>
        {
            if (owner != null) owner.StateChanged -= OwnerChanged;
            owner = null;
            Release();
        };
        IsVisibleChanged += (s, e) => Refresh();
        idle.Tick += (s, e) => Trim(true);
    }

    private void Trim(bool low)
    {
        idle.Stop();
        if (!low) idle.Start();
        if (!ready || browser == null || trimmed == low) return;
        trimmed = low;
        try
        {
            browser.CoreWebView2.MemoryUsageTargetLevel = low
                ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
        }
        catch (Exception error) { Trace.WriteLine(error); }
    }

    private void OwnerChanged(object sender, EventArgs e) { Refresh(); }

    public void SetEffect(int effect, int preset, Color tint)
    {
        string color = String.Format("#{0:X2}{1:X2}{2:X2}", tint.R, tint.G, tint.B);
        Configure(effect, json.Serialize(new { effect, preset, color }));
    }

    internal void SetTitle(int preset, string text, int size, Color tint)
    {
        responsive = true;
        int pad = PullRoom;
        Margin = new Thickness(-pad);
        Configure(6, json.Serialize(new { effect=6, preset, text, size, pad, color=tint.ToString().Substring(3).Insert(0,"#") }));
    }

    private void Configure(int effect, string value)
    {
        if (value == configuration) return;
        scene = effect;
        configuration = value;
        failed = false;
        recoveries = 0;
        message.Text = "";
        Refresh();
        if (!ready) return;
        Trim(false);
        browser.CoreWebView2.PostWebMessageAsJson(configuration);
    }

    private async void Refresh()
    {
        if (!IsVisible || !IsLoaded || scene == 0 || owner == null || owner.WindowState == WindowState.Minimized)
        {
            Release();
            return;
        }
        if (browser != null || failed) return;
        WebView2CompositionControl current = null;
        try
        {
            if (!loaderSet)
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(EffectFiles.LoaderFolder());
                loaderSet = true;
            }
            if (html == null)
                using (var stream = typeof(ConsoleBackdrop).Assembly.GetManifestResourceStream("Scene.html"))
                using (var copy = new MemoryStream())
                {
                    stream.CopyTo(copy);
                    html = copy.ToArray();
                }
            current = new WebView2CompositionControl {
                DefaultBackgroundColor = System.Drawing.Color.Transparent,
                Focusable = false, IsHitTestVisible = false,
                CreationProperties = new CoreWebView2CreationProperties {
                    UserDataFolder = Path.Combine(EffectFiles.DataDirectory, "effects-browser"),
                    // Every view shows the same local page: one renderer process is enough, and nothing needs the network.
                    AdditionalBrowserArguments = "--renderer-process-limit=1 --disable-background-networking"
                }
            };
            browser = current;
            Children.Insert(0, current);
            await current.EnsureCoreWebView2Async();
            if (browser != current) return;
            var core = current.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
            core.NewWindowRequested += (s, e) => e.Handled = true;
            core.ProcessFailed += (s, e) =>
            {
                LastProcessFailure = e.ProcessFailedKind + " / " + e.Reason + " (" + e.ExitCode + ")";
                Trace.WriteLine("Effects WebView2: " + LastProcessFailure);
                // A crashed renderer leaves an empty frame: rebuild the view, at most twice per scene.
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (current != browser) return;
                    Release();
                    if (++recoveries > 2) { failed = true; message.Text = FailureText; return; }
                    Refresh();
                }));
            };
            core.NavigationStarting += (s, e) => { if (e.Uri != "about:blank" && e.Uri != SceneUri) e.Cancel = true; };
            core.AddWebResourceRequestedFilter("https://vcm.effects/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (s, e) =>
            {
                var environment = core.Environment;
                e.Response = e.Request.Uri == SceneUri
                    ? environment.CreateWebResourceResponse(new MemoryStream(html, false), 200, "OK", "Content-Type: text/html; charset=utf-8")
                    : environment.CreateWebResourceResponse(null, 404, "Not Found", "");
            };
            core.WebMessageReceived += (s, e) =>
            {
                if (current != browser) return;
                string messageType = SceneMessage(e.Source, e.WebMessageAsJson, ready, scene);
                if (messageType == "effect-error")
                {
                    // The scene cannot run on this GPU; leave the message instead of an empty frame.
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (current != browser || scene != 7) return;
                        Release();
                        failed = true;
                        message.Text = UnsupportedText ?? FailureText;
                    }));
                    return;
                }
                if (messageType != "ready") return;
                ready = true;
                trimmed = false;
                core.PostWebMessageAsJson(json.Serialize(new { reducedMotion }));
                core.PostWebMessageAsJson(configuration);
                SetBrightness(brightness);
                Trim(false);
            };
            core.Navigate(SceneUri);
        }
        catch (Exception error)
        {
            if (current != browser) return;
            Release();
            failed = true;
            message.Text = scene == 6 ? (string)json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(configuration)["text"] : FailureText;
            message.ToolTip = error.Message;
            Trace.WriteLine(error);
        }
    }

    private static string SceneMessage(string source, string payload, bool ready, int scene)
    {
        if (source != SceneUri) return null;
        if (!ready && payload == "\"ready\"") return "ready";
        if (ready && scene == 7 && payload == "\"effect-error\"") return "effect-error";
        return null;
    }

    private void Release()
    {
        idle.Stop();
        trimmed = false;
        ready = false;
        if (browser == null) return;
        var old = browser;
        browser = null;
        Children.Remove(old);
        old.Dispose();
    }

    internal void Pointer(string type, Point p)
    {
        if (!ready || browser == null || reducedMotion) return;
        if (type == "pointermove" && clock.ElapsedMilliseconds - lastPointer < (responsive ? 12 : 37)) return;
        if (type == "pointermove") lastPointer = clock.ElapsedMilliseconds;
        Trim(false);
        browser.CoreWebView2.PostWebMessageAsJson(json.Serialize(new { type, x = p.X, y = p.Y }));
    }
}
