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
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new Application();
        int result = 1;
        var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        RuntimeHelpers.RunClassConstructor(assembly.GetType("Launcher").TypeHandle);
        var type = assembly.GetType("ConsoleBackdrop");
        var surface = (Grid)Activator.CreateInstance(type);
        var window = new Window { Width = 685, Height = 450, Content = surface, ShowActivated = false, Title = "Vencord Manager · test des effets" };
        window.ContentRendered += async (s,e) =>
        {
            try
            {
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var set = type.GetMethod("SetEffect");
                bool titles = args.Length > 1 && args[1] == "--titles";
                if (titles) { window.Width=225; window.Height=95; }
                foreach (int scene in titles ? new[] {6,7,8,9,10,11} : new[] {3,1,2,4,5,8,9,7})
                {
                    if(titles) type.GetMethod("SetTitle",flags).Invoke(surface,new object[]{scene-6,"Vencord",24,Colors.HotPink});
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
                    if(scene==3)
                    {
                        var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(surface);
                        int[] pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
                        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                        if(new HashSet<int>(pixels).Count < 16) throw new Exception("WPF composition is blank");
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
                result=0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); Console.Error.WriteLine("Dernier incident WebView2 : " + (type.GetProperty("LastProcessFailure",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(surface) ?? "aucun")); }
            finally { window.Close(); }
        };
        app.Run(window);
        return result;
    }
}
