using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

internal static class InstallerTrustTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static string Digest(string path)
    {
        using (var file = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return "sha256:" + BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
    }

    private sealed class Asset : HttpMessageHandler
    {
        public byte[] Bytes;
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            if (Bytes == null) throw new HttpRequestException("Simulation hors ligne");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) });
        }
    }

    internal static void Run(Type type, string root, string stub)
    {
        // Aucun constructeur WPF : ni préférences réelles, ni détection des clients installés.
        object launcher = FormatterServices.GetUninitializedObject(type);
        string folder = Directory.CreateDirectory(Path.Combine(root, "cli-test")).FullName;
        string cache = Path.Combine(folder, "installer", "VencordInstallerCli.exe");
        string client = Directory.CreateDirectory(Path.Combine(folder, "Discord")).FullName;
        Directory.CreateDirectory(Path.Combine(client, "app-1.0.0", "resources"));
        File.WriteAllText(Path.Combine(client, "installer-no-change"), "");
        string marker = Path.Combine(client, "installer-ran.txt");
        var asset = new Asset { Bytes = File.ReadAllBytes(stub) };
        type.GetField("installerDigest", Members).SetValue(launcher, Digest(stub));
        type.GetField("installerClient", Members).SetValue(launcher, new Func<HttpClient>(() => new HttpClient(asset, false)));
        type.GetField("preferencesFile", Members).SetValue(launcher, Path.Combine(folder, "prefs.txt"));
        type.GetField("language", Members).SetValue(launcher, "fr");

        int launches = 0;
        Func<string, Task> start = path =>
        {
            bool locked = false;
            try { using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { } }
            catch (IOException) { locked = true; }
            if (!locked) throw new Exception("Le CLI vérifié est accessible en écriture avant le lancement.");
            launches++;
            using (var process = Process.Start(new ProcessStartInfo(path, "--install --location \"" + client + "\"")
                { UseShellExecute = false, CreateNoWindow = true }))
                if (!process.WaitForExit(5000) || process.ExitCode != 0) throw new Exception("Échec du faux CLI.");
            return Task.FromResult(0);
        };
        using (var operation = new CancellationTokenSource())
        using (asset)
        {
            type.GetField("operation", Members).SetValue(launcher, operation);
            Action run = () => ((Task)type.GetMethod("WithVerifiedInstaller", Members)
                .Invoke(launcher, new object[] { start })).GetAwaiter().GetResult();
            Action<string> refused = key =>
            {
                int before = launches;
                string expected = (string)type.GetMethod("T", Members).Invoke(launcher, new object[] { key });
                try { run(); }
                catch (InvalidOperationException error)
                {
                    if (error.Message == expected && expected != key && launches == before && !File.Exists(marker)) return;
                    throw;
                }
                throw new Exception("Refus attendu : " + key);
            };

            run();
            Check(launches == 1 && asset.Requests == 1 && File.Exists(marker), "CLI téléchargé vérifié et lancé.");
            File.Delete(marker);
            asset.Bytes = null;
            File.SetLastWriteTimeUtc(cache, DateTime.UtcNow.AddDays(-10));
            run();
            Check(launches == 2 && asset.Requests == 1 && File.Exists(marker), "Hors ligne, cache vérifié lancé sans réseau.");
            File.Delete(marker);

            File.AppendAllText(cache, "x");
            string modifiedDigest = Digest(cache);
            refused("InstallerIntegrity");
            Check(asset.Requests == 2 && Digest(cache) == modifiedDigest,
                "Hors ligne avec cache non conforme, refus avant lancement et cache intact.");

            asset.Bytes = File.ReadAllBytes(stub);
            run();
            Check(launches == 3 && asset.Requests == 3 && File.Exists(marker) && Digest(cache) == Digest(stub),
                "En ligne, cache non conforme remplacé par le CLI vérifié puis lancé.");
            File.Delete(marker);
            File.Delete(cache);
            asset.Bytes = File.ReadAllBytes(stub).Concat(new byte[] { 1 }).ToArray();
            refused("InstallerIntegrity");
            Check(!File.Exists(cache) && Directory.GetFiles(Path.GetDirectoryName(cache), "*.tmp").Length == 0,
                "Téléchargement modifié refusé avant lancement, cache et temporaires absents.");

            asset.Bytes = new byte[2048];
            refused("InstallerIntegrity");
            asset.Bytes = File.ReadAllBytes(stub);
            type.GetField("installerDigest", Members).SetValue(launcher, "sha256:invalide");
            refused("InstallerIntegrity");
            type.GetField("installerDigest", Members).SetValue(launcher, Digest(stub));
            Check(!File.Exists(cache), "Fichier non exécutable et empreinte de référence invalide refusés avant lancement.");

            asset.Bytes = null;
            foreach (string language in new[] { "fr", "en", "tr", "ar" })
            {
                type.GetField("language", Members).SetValue(launcher, language);
                refused("InstallerOffline");
                string message = (string)type.GetMethod("T", Members).Invoke(launcher, new object[] { "InstallerIntegrity" });
                var help = type.GetMethod("ExplainError", Members).Invoke(launcher, new object[] { new InvalidOperationException(message) });
                if ((string)help.GetType().GetField("Code").GetValue(help) != "VCM-DIS-01" ||
                    !((string)help.GetType().GetField("Solution").GetValue(help)).Contains("VencordInstallerCli.exe"))
                    throw new Exception("Aide du CLI absente en " + language);
            }
            Check(launches == 3, "Hors ligne sans cache, refus traduit dans les 4 langues, aucun lancement.");
        }
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Console.WriteLine("OK  " + message);
    }
}
