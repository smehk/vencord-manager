using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

internal sealed partial class Launcher
{
    private const string ReleaseRepo = "smehk/vencord-manager-downloads";
    private const string ReleaseApi = "https://api.github.com/repos/" + ReleaseRepo + "/releases/latest";
    private const string ReleaseAsset = "VencordManager.exe";
    private static readonly Version AppVersion = Assembly.GetExecutingAssembly().GetName().Version;
    private PublishedUpdate availableUpdate;
    private bool checkingRelease;
    private Func<HttpClient> updateClient = ReleaseClient;

    private sealed class PublishedUpdate
    {
        public Version Version;
        public Uri Download;
        public string Digest;
        public long Size;
        public string Notes;
    }

    private void InitializeAppUpdates()
    {
        View<Button>("ReleaseCheck").Click += async (s, e) => await CheckAppUpdate(true);
        InitializeUpdatePage();
    }

    private void StartUpdateChecks()
    {
        window.Loaded += async (s, e) => await CheckAppUpdate(false);
        Task.Run(() =>
        {
            RemoveStaleFolders("vcm-up-", TimeSpan.FromMinutes(10));
            // Another window may still be waiting for an answer about its archive.
            RemoveStaleFolders("vcm-import-", TimeSpan.FromDays(1));
        });
    }

    // The update helper cannot delete its own folder while it runs, so the next launch clears it.
    private static void RemoveStaleFolders(string prefix, TimeSpan age)
    {
        try
        {
            string running = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            var cutoff = DateTime.UtcNow - age;
            foreach (string folder in Directory.EnumerateDirectories(Path.GetTempPath(), prefix + "*"))
            {
                try
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder), "^" + prefix + "[0-9a-f]{32}$")) continue;
                    if (String.Equals(folder.TrimEnd('\\'), running.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                    if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                    if (Directory.GetCreationTimeUtc(folder) > cutoff) continue;
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
    }

    private void TranslateAppUpdates()
    {
        View<Button>("ReleaseCheck").Content = T("ReleaseCheck");
        View<TextBlock>("ReleaseVersion").Text = String.Format(T("ReleaseVersion"), AppVersion.ToString(3));
        var button = View<Button>("ReleaseAvailable");
        button.Content = availableUpdate == null ? "" : String.Format(T("ReleaseAvailable"), availableUpdate.Version.ToString(3));
        button.Visibility = availableUpdate == null ? Visibility.Collapsed : Visibility.Visible;
        PaintUpdatePage();
    }

    private async Task CheckAppUpdate(bool manual)
    {
        if (checkingRelease || (manual && busy)) return;
        checkingRelease = true;
        View<Button>("ReleaseCheck").IsEnabled = false;
        try
        {
            using (var http = ReleaseClient())
            using (var response = await http.GetAsync(ReleaseApi))
            {
                var release = response.StatusCode == HttpStatusCode.NotFound ? null
                    : ReadRelease(await ReadReleaseResponse(response));
                availableUpdate = release != null && release.Version > AppVersion ? release : null;
                updatePagePending = availableUpdate != null;
                TranslateAppUpdates();
                if (manual) ReportNotice(availableUpdate == null ? "ReleaseCurrent" : "ReleaseFound");
            }
        }
        catch (Exception error)
        {
            if (manual) ReportNotice("ReleaseCheckFailed", error.Message);
        }
        finally
        {
            checkingRelease = false;
            View<Button>("ReleaseCheck").IsEnabled = !busy;
        }
        ShowUpdateWhenIdle();
    }

    private static async Task<string> ReadReleaseResponse(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    private static HttpClient ReleaseClient()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("VencordManager/" + AppVersion.ToString(3));
        return http;
    }

    private static PublishedUpdate ReadRelease(string json)
    {
        var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
        Version version;
        object tag, assets, body;
        if (data == null || !data.TryGetValue("tag_name", out tag) ||
            !Version.TryParse((tag as string ?? "").TrimStart('v'), out version) || version.Build < 0 ||
            !data.TryGetValue("assets", out assets)) return null;

        var entries = assets as System.Collections.IEnumerable;
        if (entries == null) return null;
        data.TryGetValue("body", out body);
        foreach (var entry in entries)
        {
            var asset = entry as Dictionary<string, object>;
            object name, url, digest, size;
            Uri uri;
            if (asset == null || !asset.TryGetValue("name", out name) || (name as string) != ReleaseAsset ||
                !asset.TryGetValue("digest", out digest) || !ValidDigest(digest as string) ||
                !asset.TryGetValue("browser_download_url", out url) || !Uri.TryCreate(url as string, UriKind.Absolute, out uri) ||
                uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com" ||
                !uri.AbsolutePath.StartsWith("/" + ReleaseRepo + "/releases/download/", StringComparison.OrdinalIgnoreCase) ||
                !asset.TryGetValue("size", out size)) continue;

            long length = Convert.ToInt64(size);
            if (length < 1024 || length > 32 * 1024 * 1024) continue;
            return new PublishedUpdate { Version = new Version(version.Major, version.Minor, version.Build, 0),
                Download = uri, Digest = (string)digest, Size = length, Notes = body as string };
        }
        return null;
    }

    private static bool ValidDigest(string value)
    {
        return value != null && value.Length == 71 && value.StartsWith("sha256:", StringComparison.Ordinal) &&
            value.Substring(7).All(Uri.IsHexDigit);
    }

    private static string HashFile(string file)
    {
        using (var stream = File.OpenRead(file)) return HashStream(stream);
    }

    private static string HashStream(Stream stream)
    {
        using (var hash = SHA256.Create())
            return "sha256:" + BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private async Task StageAppUpdate(PublishedUpdate update, CancellationToken token, Action<long> progress, string tempRoot = null)
    {
        string folder = Path.Combine(tempRoot ?? Path.GetTempPath(), "vcm-up-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string payload = Path.Combine(folder, "payload.exe");
        string helper = Path.Combine(folder, "vcm-update.exe");
        bool handedOff = false;
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var http = updateClient())
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(2));
                using (var response = await http.GetAsync(update.Download, HttpCompletionOption.ResponseHeadersRead, timeout.Token))
                {
                    response.EnsureSuccessStatusCode();
                    using (var source = await response.Content.ReadAsStreamAsync())
                    using (var output = new FileStream(payload, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                    {
                        byte[] buffer = new byte[65536];
                        int count;
                        long total = 0;
                        while ((count = await source.ReadAsync(buffer, 0, buffer.Length, timeout.Token)) != 0)
                        {
                            total += count;
                            if (total > update.Size) throw new InvalidDataException(T("ReleaseInvalid"));
                            await output.WriteAsync(buffer, 0, count, timeout.Token);
                            progress(total);
                        }
                        if (total != update.Size) throw new InvalidDataException(T("ReleaseInvalid"));
                    }
                }
            }

            if (!String.Equals(HashFile(payload), update.Digest, StringComparison.OrdinalIgnoreCase) ||
                !IsExpectedProduct(payload, update.Version)) throw new InvalidDataException(T("ReleaseInvalid"));
            token.ThrowIfCancellationRequested();
            string current = Assembly.GetExecutingAssembly().Location;
            File.Copy(current, helper);
            token.ThrowIfCancellationRequested();
            int pid;
            using (var process = Process.GetCurrentProcess()) pid = process.Id;
            using (var process = Process.Start(new ProcessStartInfo(helper, "--apply-release " + pid + " " +
                QuoteArgument(current) + " " + update.Version + " " + update.Digest)
            { UseShellExecute = false, CreateNoWindow = true })) handedOff = process != null;
            if (!handedOff) throw new InvalidOperationException(T("ReleaseInvalid"));
        }
        finally
        {
            if (!handedOff)
            {
                foreach (string file in new[] { payload, helper })
                    try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                try { Directory.Delete(folder); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static bool IsExpectedProduct(string file, Version expected)
    {
        var info = FileVersionInfo.GetVersionInfo(file);
        return info.ProductName == "Vencord Manager" &&
            new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart) == expected;
    }

    private static void ApplyStagedRelease(string[] args)
    {
        string helper = Assembly.GetExecutingAssembly().Location;
        if (args.Length != 5 || Path.GetFileName(helper) != "vcm-update.exe") return;
        int pid;
        Version version;
        if (!Int32.TryParse(args[1], out pid) || !Version.TryParse(args[3], out version) ||
            !ValidDigest(args[4]) || version <= AppVersion) return;

        string target = FullLocalPath(args[2]);
        if (target == null || !File.Exists(target)) return;
        string payload = Path.Combine(Path.GetDirectoryName(helper), "payload.exe");
        string staged = target + ".new-" + Guid.NewGuid().ToString("N");
        string backup = staged + ".previous";
        try
        {
            using (var current = Process.GetProcessById(pid))
                if (!current.WaitForExit(30000)) return;
        }
        catch (ArgumentException) { }

        bool replaced = false;
        try
        {
            if (!IsExpectedProduct(target, AppVersion) || !IsExpectedProduct(payload, version) ||
                !String.Equals(HashFile(payload), args[4], StringComparison.OrdinalIgnoreCase)) return;
            File.Copy(payload, staged);
            File.Replace(staged, target, backup);
            replaced = true;
            using (Process.Start(new ProcessStartInfo(target)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(target)
            })) { }
            try { File.Delete(backup); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        catch (Exception error)
        {
            if (replaced && File.Exists(backup))
                try { File.Replace(backup, target, null); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            MessageBox.Show(error.Message, "Vencord Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            foreach (string file in new[] { staged, payload })
                try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
