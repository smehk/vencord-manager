using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;

internal static class UpdateCleanupTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Type type, string scratch)
    {
        var app = FormatterServices.GetUninitializedObject(type);
        type.GetField("language", Private).SetValue(app, "fr");
        var update = type.GetMethod("ReadRelease", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] {
            "{\"tag_name\":\"v99.0.0\",\"assets\":[{\"name\":\"VencordManager.exe\",\"size\":131072,\"digest\":\"sha256:" +
            new string('a', 64) + "\",\"browser_download_url\":\"https://github.com/smehk/vencord-manager-downloads/releases/download/v99.0.0/VencordManager.exe\"}]}" });
        string root = Directory.CreateDirectory(Path.Combine(scratch, "update-cleanup")).FullName;
        string other = Directory.CreateDirectory(Path.Combine(root, "vcm-up-" + new string('b', 32))).FullName;
        string sibling = Path.Combine(other, "payload.exe");
        string installed = Path.Combine(root, "VencordManager.exe");
        File.WriteAllText(sibling, "autre tentative");
        File.WriteAllText(installed, "exécutable en place");

        foreach (string scenario in new[] { "Annulation", "Erreur réseau", "Empreinte invalide" })
        using (var cancellation = new CancellationTokenSource())
        {
            bool wrotePayload = false;
            var data = new Download(scenario == "Erreur réseau");
            type.GetField("updateClient", Private).SetValue(app, new Func<HttpClient>(() => new HttpClient(data)));
            Action<long> progress = received =>
            {
                wrotePayload = received > 0;
                if (scenario == "Annulation") cancellation.Cancel();
            };
            var task = (Task)type.GetMethod("StageAppUpdate", Private).Invoke(app, new object[] { update, cancellation.Token, progress, root });
            Exception failure = null;
            try { task.GetAwaiter().GetResult(); }
            catch (Exception error) { failure = error; }
            bool expected = scenario == "Annulation" ? failure is OperationCanceledException :
                scenario == "Erreur réseau" ? failure is IOException : failure is InvalidDataException;
            var directories = Directory.GetDirectories(root);
            if (!expected || !wrotePayload || directories.Length != 1 || directories[0] != other ||
                File.ReadAllText(sibling) != "autre tentative" || File.ReadAllText(installed) != "exécutable en place")
                throw new Exception(scenario + " : échec ou nettoyage inattendu.", failure);
            Console.WriteLine("OK  " + scenario + " : seule la tentative de mise à jour est nettoyée.");
        }
    }

    private sealed class Download : HttpMessageHandler
    {
        private readonly bool interrupted;

        internal Download(bool interrupted) { this.interrupted = interrupted; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Payload(interrupted)) });
        }
    }

    private sealed class Payload : MemoryStream
    {
        private readonly bool interrupted;

        internal Payload(bool interrupted) : base(new byte[131072]) { this.interrupted = interrupted; }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        {
            if (interrupted && Position != 0) throw new IOException("Connexion interrompue après le premier bloc.");
            return base.ReadAsync(buffer, offset, count, token);
        }
    }
}
