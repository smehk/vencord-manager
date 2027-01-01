using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class EffectsTest
{
    // Pulls one letter of the Elastic Mesh title and checks that the others stay still, then that it springs back.
    private static async Task PullLetter(Type type, Grid surface, dynamic web)
    {
        var pointer = type.GetMethod("Pointer", BindingFlags.Instance | BindingFlags.NonPublic);
        Action<string, double, double> send = (name, x, y) => pointer.Invoke(surface, new object[] { name, new Point(x, y) });
        send("pointerleave", -1, -1);
        await Task.Delay(2500);
        int[] rest = await LetterTops(web);
        // The last letter: its neighbours are all on the left.
        int right = Array.FindLastIndex(rest, top => top >= 0);
        int left = right;
        while (left > 0 && rest[left - 1] >= 0) left--;
        double scale = rest.Length / surface.ActualWidth;
        double startX = (right - 3 * scale) / scale, startY = surface.ActualHeight / 2;
        send("pointermove", startX, startY);
        send("pointerdown", startX, startY);
        for (int i = 1; i <= 20; i++) { send("pointermove", startX, startY - 14.0 * i / 20); await Task.Delay(20); }
        await Task.Delay(700);
        int[] pulled = await LetterTops(web);
        await RequireSmooth(web, 11);
        string shot = Environment.GetEnvironmentVariable("VCM_PULL_SHOT");
        if (!String.IsNullOrEmpty(shot))
            using (var file = File.Create(shot))
            {
                dynamic core = web.CoreWebView2;
                var format = core.GetType().Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat");
                await core.CapturePreviewAsync((dynamic)Enum.Parse(format, "Png"), file);
            }
        send("pointerup", startX, startY - 14);
        send("pointerleave", -1, -1);
        await Task.Delay(2500);
        int[] released = await LetterTops(web);
        int movedLetter = 0, movedOthers = 0, returned = 0;
        for (int x = left + 2; x < right - 2; x++)
        {
            movedLetter = Math.Max(movedLetter, rest[x] - pulled[x]);
            returned = Math.Max(returned, Math.Abs(rest[x] - released[x]));
        }
        for (int x = 0; x < left - 2; x++) movedOthers = Math.Max(movedOthers, Math.Abs(rest[x] - pulled[x]));
        Console.WriteLine("Elastic Mesh : lettre tirée {0} px, autres lettres {1} px, écart après relâchement {2} px", movedLetter, movedOthers, returned);
        if (movedLetter < 5 * scale) throw new Exception("The pulled letter did not move");
        if (movedOthers > 2) throw new Exception("Pulling one letter moved the others");
        if (returned > 2) throw new Exception("The released letter did not return");
        await RequireRest(web, 11);
        // Upright letters: none hangs over its neighbour, so an empty column always separates them.
        type.GetMethod("SetTitle", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(surface, new object[] { 5, "HMNHM", 24, Colors.HotPink });
        await Task.Delay(4000);
        await PushLetters(surface, web, send);
    }

    // Pulls a letter sideways, slowly then at once: its neighbours must be pushed, never covered, then come back.
    private static async Task PushLetters(Grid surface, dynamic web, Action<string, double, double> send)
    {
        int[] rest = await LetterTops(web);
        var letters = Letters(rest);
        double scale = rest.Length / surface.ActualWidth, y = surface.ActualHeight / 2;
        // The last letter to the left, the first one to the right, then one in the middle to each side.
        foreach (var pull in new[] { new[] { letters.Count - 1, -1, 20 }, new[] { 0, 1, 20 }, new[] { letters.Count / 2, 1, 1 }, new[] { letters.Count / 2, -1, 1 } })
        {
            int[] letter = letters[pull[0]];
            // On the stem, which has ink at the middle height.
            double x = (pull[1] < 0 ? letter[1] - 3 * scale : letter[0] + 3 * scale) / scale;
            send("pointermove", x, y);
            await Task.Delay(60);
            send("pointerdown", x, y);
            for (int i = 1; i <= pull[2]; i++) { send("pointermove", x + pull[1] * 18.0 * i / pull[2], y); await Task.Delay(20); }
            await Task.Delay(900);
            await Pixels(web, "11-pousse-" + pull[0] + (pull[1] < 0 ? "-gauche" : "-droite"));
            var pushed = Letters(await LetterTops(web));
            int held = pull[0], next = held + pull[1];
            if (pushed.Count != letters.Count) throw new Exception("Letters overlap when letter " + held + " is pulled: " + pushed.Count + " left out of " + letters.Count);
            int side = pull[1] < 0 ? 0 : 1;
            double moved = (pushed[held][side] - letters[held][side]) * pull[1] / scale, given = (pushed[next][side] - letters[next][side]) * pull[1] / scale;
            send("pointerup", x + pull[1] * 18, y);
            send("pointerleave", -1, -1);
            await Task.Delay(2800);
            int[] back = await LetterTops(web);
            int off = 0;
            for (int i = 0; i < rest.Length; i++) if (rest[i] >= 0 && back[i] >= 0) off = Math.Max(off, Math.Abs(rest[i] - back[i]));
            var home = Letters(back);
            Console.WriteLine("Elastic Mesh : lettre {0} tirée de {1:F0} px, voisine poussée de {2:F0} px, {3} lettres séparées, écart au retour {4} px", held, moved, given, pushed.Count, off);
            if (moved < 4) throw new Exception("The pulled letter did not move sideways: " + held);
            if (given < 2) throw new Exception("The neighbour was not pushed by letter " + held);
            if (home.Count != letters.Count || Math.Abs(home[next][0] - letters[next][0]) > 1) throw new Exception("The pushed letters did not come back");
            await RequireRest(web, 11);
        }
    }

    // First and last column of each run of ink.
    private static List<int[]> Letters(int[] tops)
    {
        var found = new List<int[]>();
        for (int x = 0; x < tops.Length; x++)
        {
            if (tops[x] < 0) continue;
            int start = x;
            while (x + 1 < tops.Length && tops[x + 1] >= 0) x++;
            if (x - start > 1) found.Add(new[] { start, x });
        }
        return found;
    }

    // Hovers, holds and releases: the title must react to each, then come back exactly to rest.
    private static async Task PlayWithTitle(Type type, Grid surface, dynamic web, int scene)
    {
        var pointer = type.GetMethod("Pointer", BindingFlags.Instance | BindingFlags.NonPublic);
        Action<string, double, double> send = (name, x, y) => pointer.Invoke(surface, new object[] { name, new Point(x, y) });
        send("pointerleave", -1, -1);
        await Task.Delay(2500);
        int[] rest = await Pixels(web, scene + "-repos");
        double y0 = surface.ActualHeight / 2 + 3;
        for (int i = 0; i <= 20; i++) { send("pointermove", surface.ActualWidth * (.3 + .25 * i / 20), y0); await Task.Delay(20); }
        int[] hover = await Pixels(web, scene + "-survol");
        send("pointerdown", surface.ActualWidth * .55, y0);
        // Longer than the usual 2.4 s of animation: holding still must keep the title alive.
        await Task.Delay(3000);
        int[] held = await Pixels(web, scene + "-maintien");
        // Random effects pause now and then: one still moment is not a stopped title.
        int[] later = held;
        for (int i = 0; i < 10 && Difference(held, later) < 60; i++)
        {
            await Task.Delay(130);
            later = await Pixels(web, scene + "-maintien2");
        }
        await RequireSmooth(web, scene);
        send("pointerup", surface.ActualWidth * .55, y0);
        await Task.Delay(120);
        int[] thrown = await Pixels(web, scene + "-relache");
        send("pointerleave", -1, -1);
        await Task.Delay(3200);
        int[] back = await Pixels(web, scene + "-retour");
        int[] changes = { Difference(rest, hover), Difference(hover, held), Difference(held, later), Difference(rest, thrown), Difference(rest, back) };
        Console.WriteLine("Titre {0} : survol {1}, maintien {2}, encore animé {3}, relâché {4}, retour {5} pixels changés", scene,
            changes[0], changes[1], changes[2], changes[3], changes[4]);
        for (int i = 0; i < 4; i++) if (changes[i] < 60) throw new Exception("Title did not react: " + scene + "/" + i);
        if (changes[4] > 12) throw new Exception("Title did not settle: " + scene);
        await RequireRest(web, scene);
    }

    // Counts the frames really drawn while the pointer is held on the title.
    private static async Task RequireSmooth(dynamic web, int scene)
    {
        await CountFrames(web);
        var elapsed = Stopwatch.StartNew();
        await Task.Delay(1500);
        double frames = Double.Parse((string)await web.ExecuteScriptAsync("window.restFrames")) / elapsed.Elapsed.TotalSeconds;
        Console.WriteLine("Titre {0} : {1:F0} images par seconde", scene, frames);
        // The target is 60. The margin covers a busy computer, and still excludes the old 24.
        if (frames < 45) throw new Exception("Title is not smooth: " + scene);
    }

    private static async Task CountFrames(dynamic web)
    {
        await web.ExecuteScriptAsync("window.restFrames=0; if(!window.restRAF){window.restRAF=window.requestAnimationFrame; window.requestAnimationFrame=fn=>{window.restFrames++; return window.restRAF(fn)}}");
    }

    // These titles have no time limit, so they must stop asking for frames on their own.
    private static async Task RequireRest(dynamic web, int scene)
    {
        await CountFrames(web);
        await Task.Delay(1200);
        string frames = await web.ExecuteScriptAsync("window.restFrames");
        Console.WriteLine("Titre {0} au repos : {1} image demandée en 1,2 s", scene, frames);
        if (frames != "0") throw new Exception("Title still running at rest: " + scene);
    }

    private static int Difference(int[] first, int[] second)
    {
        int count = 0;
        for (int i = 0; i < Math.Min(first.Length, second.Length); i++)
            if (Math.Abs((first[i] >> 24 & 255) - (second[i] >> 24 & 255)) > 24 || Math.Abs((first[i] >> 8 & 255) - (second[i] >> 8 & 255)) > 24) count++;
        return count;
    }

    private static async Task<int[]> Pixels(dynamic web, string name)
    {
        using (var stream = new MemoryStream())
        {
            dynamic core = web.CoreWebView2;
            var format = core.GetType().Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat");
            await core.CapturePreviewAsync((dynamic)Enum.Parse(format, "Png"), stream);
            // Optional, to look at the titles: folder that receives every step.
            string shots = Environment.GetEnvironmentVariable("VCM_TITLE_SHOTS");
            if (!String.IsNullOrEmpty(shots)) File.WriteAllBytes(Path.Combine(shots, name + ".png"), stream.ToArray());
            stream.Position = 0;
            using (var image = new System.Drawing.Bitmap(stream))
            {
                var pixels = new int[image.Width * image.Height];
                for (int y = 0; y < image.Height; y++)
                    for (int x = 0; x < image.Width; x++) pixels[y * image.Width + x] = image.GetPixel(x, y).ToArgb();
                return pixels;
            }
        }
    }

    // First opaque, bright pixel of each column (-1 when empty): the outline of the letters, without their shadow.
    private static async Task<int[]> LetterTops(dynamic web)
    {
        using (var stream = new MemoryStream())
        {
            dynamic core = web.CoreWebView2;
            var format = core.GetType().Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat");
            await core.CapturePreviewAsync((dynamic)Enum.Parse(format, "Png"), stream);
            stream.Position = 0;
            using (var image = new System.Drawing.Bitmap(stream))
            {
                var tops = new int[image.Width];
                for (int x = 0; x < image.Width; x++)
                {
                    tops[x] = -1;
                    for (int y = 0; y < image.Height; y++)
                    {
                        var pixel = image.GetPixel(x, y);
                        if (pixel.A < 160 || Math.Max(pixel.R, pixel.B) < 60) continue;
                        tops[x] = y;
                        break;
                    }
                }
                return tops;
            }
        }
    }

    private static void TestSceneMessage(Type type)
    {
        const string source = "https://vcm.effects/scene.html";
        var message = type.GetMethod("SceneMessage", BindingFlags.Static | BindingFlags.NonPublic);
        if (message.Invoke(null, new object[] { "https://unexpected.invalid/scene.html", "\"ready\"", false, 7 }) != null ||
            message.Invoke(null, new object[] { source, "\"effect-error\"", true, 3 }) != null ||
            message.Invoke(null, new object[] { source, "{\"type\":\"ready\"}", false, 7 }) != null ||
            !Equals(message.Invoke(null, new object[] { source, "\"ready\"", false, 7 }), "ready") ||
            !Equals(message.Invoke(null, new object[] { source, "\"effect-error\"", true, 7 }), "effect-error"))
            throw new Exception("Filtrage des messages WebView2 incorrect.");
        Console.WriteLine("OK  WPF : origine, type et état de scène contrôlés.");
    }

    private static async Task TestLiveMotion(Type type, Grid surface, dynamic web, bool title)
    {
        var change = type.GetMethod("SetReducedMotion", BindingFlags.Instance | BindingFlags.NonPublic);
        change.Invoke(surface, new object[] { true });
        await Task.Delay(600);
        string reduced = await web.ExecuteScriptAsync(title
            ? "document.querySelector('#root').dataset.reducedMotion === 'true' && !document.querySelector('canvas') && document.querySelector('#root').textContent.includes('Vencord')"
            : "document.querySelector('#root').dataset.reducedMotion === 'true' && !!document.querySelector('canvas')");
        if (reduced != "true") throw new Exception("La scène WebView2 ne réagit pas au réglage réduit.");
        if (!title)
        {
            await CountFrames(web);
            await Task.Delay(1200);
            if ((string)await web.ExecuteScriptAsync("window.restFrames") != "0")
                throw new Exception("Le fond WebView2 demande encore des images en mode réduit.");
        }
        change.Invoke(surface, new object[] { false });
        await Task.Delay(450);
        await CountFrames(web);
        await Task.Delay(450);
        string restored = await web.ExecuteScriptAsync("document.querySelector('#root').dataset.reducedMotion === 'false' && !!document.querySelector('canvas') && window.restFrames > 0");
        if (restored != "true" || !ReferenceEquals(web, type.GetField("browser", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(surface)))
            throw new Exception("La scène WebView2 existante ne reprend pas les animations.");
        Console.WriteLine(title ? "OK  Titre WebView2 : texte statique puis animation rétablie sans recréer la vue." :
            "OK  Fond WebView2 : rendu fixe puis animation rétablie sans recréer la vue.");
    }

    private static async Task TestBridge(dynamic web, bool titles)
    {
        dynamic core = web.CoreWebView2;
        await web.ExecuteScriptAsync("window.bridgeCanvas = document.querySelector('canvas'); window.bridgePointers = 0;" +
            "document.addEventListener('pointermove', () => window.bridgePointers++);" +
            "window.bridgeBlocked = false; document.addEventListener('securitypolicyviolation', e => {" +
            "if (e.effectiveDirective === 'script-src-elem') window.bridgeBlocked = true; });" +
            "const script = document.createElement('script'); script.textContent = 'window.bridgeInline = true'; document.body.append(script);" +
            "chrome.webview.postMessage({type:'ready'}); chrome.webview.postMessage(42); chrome.webview.postMessage('effect-error');");
        foreach (string invalid in new[] { "null", "42", "[]", "{\"brightness\":181}", "{\"brightness\":\"50\"}",
            "{\"effect\":0,\"preset\":0,\"color\":\"#ffffff\"}", "{\"effect\":3,\"preset\":3,\"color\":\"#ffffff\"}",
            "{\"effect\":3,\"preset\":0,\"color\":\"red\"}", "{\"type\":\"click\",\"x\":10,\"y\":10}",
            "{\"type\":\"pointermove\",\"x\":50000,\"y\":10}", "{\"type\":\"pointermove\",\"x\":\"10\",\"y\":10}",
            "{\"effect\":6,\"preset\":0,\"color\":\"#ffffff\",\"size\":999,\"pad\":20,\"text\":\"test\"}",
            "{\"effect\":6,\"preset\":0,\"color\":\"#ffffff\",\"size\":24,\"pad\":20,\"text\":\"" + new string('x', 20000) + "\"}" })
            core.PostWebMessageAsJson(invalid);
        await Task.Delay(250);
        string unchanged = await web.ExecuteScriptAsync("window.bridgeCanvas === document.querySelector('canvas') && " +
            "window.bridgePointers === 0 && document.querySelector('#root').style.filter === 'none'");
        if (unchanged != "true") throw new Exception("Un message invalide a modifié la scène.");
        string blocked = await web.ExecuteScriptAsync("window.bridgeBlocked && !window.bridgeInline");
        if (blocked != "true") throw new Exception("La CSP n’a pas bloqué le script inline inattendu.");
        core.PostWebMessageAsJson("{\"brightness\":75}");
        core.PostWebMessageAsJson("{\"type\":\"pointermove\",\"x\":30,\"y\":30}");
        await Task.Delay(250);
        string accepted = await web.ExecuteScriptAsync("window.bridgePointers === 1 && document.querySelector('#root').style.filter === 'brightness(75%)'");
        core.PostWebMessageAsJson("{\"brightness\":100}");
        if (accepted != "true") throw new Exception("La scène a ignoré un message valide.");
        Console.WriteLine("OK  Pont " + (titles ? "titres" : "fonds") + " : messages inattendus ignorés, entrées valides acceptées, script inline bloqué.");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        var app = new Application();
        int result = 1;
        var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        string testData = Environment.GetEnvironmentVariable("VCM_EFFECTS_TEST_DATA");
        if (!String.IsNullOrEmpty(testData))
            assembly.GetType("EffectFiles").GetField("DataDirectory", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, testData);
        RuntimeHelpers.RunClassConstructor(assembly.GetType("Launcher").TypeHandle);
        var type = assembly.GetType("ConsoleBackdrop");
        var surface = (Grid)Activator.CreateInstance(type);
        var window = new Window { Width = 685, Height = 450, Content = surface, ShowActivated = false, Title = "Vencord Manager · test des effets" };
        window.ContentRendered += async (s,e) =>
        {
            try
            {
                TestSceneMessage(type);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var set = type.GetMethod("SetEffect");
                bool titles = args.Length > 1 && args[1] == "--titles";
                bool motionOnly = args.Length > 1 && args[1] == "--motion-only";
                bool blankComposition = false;
                if (titles) { window.Width=225; window.Height=95; }
                foreach (int scene in motionOnly ? new[] {3,6} : titles ? new[] {6,7,8,9,10,11} : new[] {3,1,2,4,8,9,7})
                {
                    if(titles || (motionOnly && scene == 6)) type.GetMethod("SetTitle",flags).Invoke(surface,new object[]{scene-6,"Vencord",24,Colors.HotPink});
                    else set.Invoke(surface, new object[] {scene, 0, Colors.HotPink});
                    for (int i=0; i<150 && !(bool)type.GetField("ready",flags).GetValue(surface) && !(bool)type.GetField("failed",flags).GetValue(surface); i++) await Task.Delay(100);
                    if (!titles && scene == 7 && (bool)type.GetField("failed",flags).GetValue(surface))
                    {
                        Console.WriteLine("Scene 7 : WebGPU indisponible sur ce PC, message affiché à la place.");
                        continue;
                    }
                    if (!(bool)type.GetField("ready",flags).GetValue(surface))
                        throw new Exception("WebView startup: " + ((TextBlock)surface.Children[surface.Children.Count-1]).ToolTip);
                    object view = type.GetField("browser",flags).GetValue(surface);
                    await Task.Delay(scene == 3 ? 4500 : 2900);
                    if (!titles && scene == 7 && (bool)type.GetField("failed",flags).GetValue(surface))
                    {
                        Console.WriteLine("Scene 7 : WebGPU indisponible sur ce PC, message affiché à la place.");
                        continue;
                    }
                    // After a renderer crash, ConsoleBackdrop disposes the view and builds a new one: never script the disposed one.
                    if (!ReferenceEquals(view, type.GetField("browser",flags).GetValue(surface)))
                    {
                        Console.WriteLine("Scene {0} : vue WebView2 recréée ({1}).", scene, type.GetProperty("LastProcessFailure",flags).GetValue(surface) ?? "cause inconnue");
                        for (int i=0; i<150 && !(bool)type.GetField("ready",flags).GetValue(surface) && !(bool)type.GetField("failed",flags).GetValue(surface); i++) await Task.Delay(100);
                        if (!(bool)type.GetField("ready",flags).GetValue(surface)) throw new Exception("WebView restart failed: " + scene);
                        view = type.GetField("browser",flags).GetValue(surface);
                        await Task.Delay(2900);
                    }
                    dynamic web = view;
                    if (motionOnly)
                    {
                        await TestLiveMotion(type, surface, web, scene == 6);
                        continue;
                    }
                    if ((!titles && scene == 3) || (titles && scene == 6))
                        await TestBridge(web, titles);
                    string canvas = await web.ExecuteScriptAsync("document.querySelector('canvas')?.width || 0");
                    if (canvas == "0" && scene < 8) throw new Exception("Canvas missing: " + scene);
                    using (var stream = new MemoryStream())
                    {
                        dynamic core = web.CoreWebView2;
                        var format = core.GetType().Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat");
                        await core.CapturePreviewAsync((dynamic)Enum.Parse(format, "Png"), stream);
                        stream.Position = 0;
                        using (var bmp = new System.Drawing.Bitmap(stream))
                        {
                            var colors = new HashSet<int>();
                            for(int x=0;x<bmp.Width;x+=3) for(int y=0;y<bmp.Height;y+=3) colors.Add(bmp.GetPixel(x,y).ToArgb());
                            Console.WriteLine("Scene {0}: {1} couleurs, canvas {2}",scene,colors.Count,canvas);
                            if (colors.Count < (titles ? 3 : 12)) throw new Exception("Blank scene: " + scene);
                            if(scene==3 && args.Length>1) bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    if (titles && scene == 11) await PullLetter(type, surface, web);
                    if (titles && scene != 11) await PlayWithTitle(type, surface, web, scene);
                    if(scene==3)
                    {
                        var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(surface);
                        int[] pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
                        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                        blankComposition = new HashSet<int>(pixels).Count < 16;
                        await web.ExecuteScriptAsync("window.testFrames=0; const originalRAF=window.requestAnimationFrame; window.requestAnimationFrame=fn=>originalRAF(t=>{window.testFrames++; fn(t)})");
                        await Task.Delay(1000);
                        Console.WriteLine("Animation callbacks in 1 s: "+await web.ExecuteScriptAsync("window.testFrames"));
                        await Task.Delay(3900);
                        string before=await web.ExecuteScriptAsync("window.testFrames");
                        var processes = new List<Process> { Process.GetCurrentProcess() };
                        foreach(var info in web.CoreWebView2.Environment.GetProcessInfos())
                            try { processes.Add(Process.GetProcessById(info.ProcessId)); } catch(ArgumentException) { }
                        double cpu = 0;
                        long memory = 0;
                        foreach(var process in processes) { cpu -= process.TotalProcessorTime.TotalMilliseconds; memory += process.WorkingSet64; }
                        var elapsed = Stopwatch.StartNew();
                        await Task.Delay(1500);
                        foreach(var process in processes) { if(!process.HasExited) cpu += process.TotalProcessorTime.TotalMilliseconds; process.Dispose(); }
                        Console.WriteLine("Idle CPU {0:F2}% of machine, sum of working sets {1:F0} MiB (includes shared pages)", cpu*100/elapsed.Elapsed.TotalMilliseconds/Environment.ProcessorCount, memory/1048576.0);
                        string after=await web.ExecuteScriptAsync("window.testFrames");
                        if(before!=after) throw new Exception("Frames still running at rest");
                        Console.WriteLine("Idle: zero frames in 1.5 s");
                        type.GetMethod("Pointer",flags).Invoke(surface,new object[]{"pointermove",new Point(325,210)});
                        await Task.Delay(500);
                        string resumed = await web.ExecuteScriptAsync("window.testFrames");
                        if(resumed==after) throw new Exception("Pointer failed to wake animation");
                    }
                }
                surface.Visibility=Visibility.Collapsed;
                await Task.Delay(200);
                if(type.GetField("browser",flags).GetValue(surface)!=null) throw new Exception("Hidden renderer still mounted");
                if (blankComposition) throw new Exception("WPF composition is blank");
                result=0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); Console.Error.WriteLine("Dernier incident WebView2 : " + (type.GetProperty("LastProcessFailure",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(surface) ?? "aucun")); }
            finally { window.Close(); }
        };
        app.Run(window);
        return result;
    }
}
