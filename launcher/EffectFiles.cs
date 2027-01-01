using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

internal static class EffectFiles
{
    internal static string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VencordLauncher");

    internal static void Register()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string name = new AssemblyName(e.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.Wpf") return null;
            return Assembly.LoadFrom(Materialize(name + ".dll", name + ".dll"));
        };
    }

    internal static string LoaderFolder()
    {
        string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
        string platform = IntPtr.Size == 4 ? "x86" : String.Equals(arch, "ARM64", StringComparison.OrdinalIgnoreCase) ? "arm64" : "x64";
        return Path.GetDirectoryName(Materialize("Loader-" + platform + ".dll", "WebView2Loader.dll"));
    }

    private static string Materialize(string resource, string filename)
    {
        using (var stream = typeof(EffectFiles).Assembly.GetManifestResourceStream(resource))
        using (var sha = SHA256.Create())
        {
            string digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            string dir = Path.Combine(DataDirectory, "effects-sdk", digest);
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, filename);
            if (!File.Exists(path))
            {
                string temporary = path + Guid.NewGuid().ToString("N");
                try
                {
                    stream.Position = 0;
                    using (var file = File.Create(temporary)) stream.CopyTo(file);
                    try { File.Move(temporary, path); } catch (IOException) { if (!File.Exists(path)) throw; }
                }
                finally { File.Delete(temporary); }
            }
            using (var file = File.OpenRead(path))
                if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") != digest)
                    throw new InvalidDataException(filename);
            return path;
        }
    }
}
