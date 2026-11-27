using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

internal static class DiscordFixture
{
    private static int Main(string[] args)
    {
        string executable = typeof(DiscordFixture).Assembly.Location;
        switch (Path.GetFileName(executable))
        {
            case "VencordInstallerCli.exe":
                return Install(args);
            case "Update.exe":
                return Restart(Path.GetDirectoryName(executable), args);
            default:
                Thread.Sleep(TimeSpan.FromSeconds(45));
                return 0;
        }
    }

    private static int Install(string[] args)
    {
        if (args.Length != 3 || args[0] != "--install" || args[1] != "--location") return 5;
        string folder = args[2];
        File.WriteAllText(Path.Combine(folder, "installer-ran.txt"), args[0]);
        if (File.Exists(Path.Combine(folder, "installer-no-change"))) return 0;

        string resources = Path.Combine(folder, "app-1.0.0", "resources");
        string archive = Path.Combine(resources, "app.asar");
        File.Copy(archive, Path.Combine(resources, "_app.asar"), true);
        string patcher = Path.Combine(Environment.GetEnvironmentVariable("VENCORD_USER_DATA_DIR"), "dist", "patcher.js");
        File.WriteAllText(archive, "require(\"" + patcher.Replace("\\", "\\\\") + "\")");
        return 0;
    }

    private static int Restart(string folder, string[] args)
    {
        if (args.Length != 2 || args[0] != "--processStart" || Path.GetFileName(args[1]) != args[1]) return 6;
        File.WriteAllText(Path.Combine(folder, "restarted.txt"), args[1]);
        using (Process.Start(new ProcessStartInfo(Path.Combine(folder, "app-1.0.0", args[1]))
        {
            UseShellExecute = false, CreateNoWindow = true
        })) { }
        return 0;
    }
}
