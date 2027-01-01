using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;

internal static class DiscordFixture
{
    [STAThread]
    private static int Main(string[] args)
    {
        string executable = typeof(DiscordFixture).Assembly.Location;
        if (args.Length > 0 && args[0] == "--hold-pipe") { Thread.Sleep(8000); return 0; }
        if (args.Length == 1 && args[0] == "--show-existing")
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(executable)), "activated.txt"), Path.GetFileName(executable));
            return 0;
        }
        if (args.Length == 2 && args[0] == "--error-with-child")
        {
            Console.Error.WriteLine("VCM_TEST_ERREUR_PETIT_ENFANT");
            Console.Out.WriteLine("VCM_TEST_STDOUT_AVANT_TIMEOUT");
            using (var child = Process.Start(new ProcessStartInfo(executable, "--hold-pipe") { UseShellExecute = false }))
                File.WriteAllText(args[1], child.Id.ToString());
            return 42;
        }
        switch (Path.GetFileName(executable))
        {
            case "git.exe":
            case "node.exe":
            case "npm.exe":
            case "pnpm.exe":
                return SetupTool(Path.GetFileNameWithoutExtension(executable), args);
            case "VencordInstallerCli.exe":
                return Install(args);
            case "Update.exe":
                return Restart(Path.GetDirectoryName(executable), args);
            default:
                string folder = Path.GetDirectoryName(Path.GetDirectoryName(executable));
                File.AppendAllText(Path.Combine(folder, "client-launches.txt"), "1\n");
                if (File.Exists(Path.Combine(folder, "fixture-window")))
                    return new Application().Run(new Window { Title = "Discord simulé", Width = 250, Height = 100,
                        WindowState = WindowState.Minimized });
                Thread.Sleep(TimeSpan.FromSeconds(45));
                return 0;
        }
    }

    private static int SetupTool(string tool, string[] args)
    {
        string folder = Environment.CurrentDirectory;
        if (tool == "git" && args[0] == "clone")
        {
            string checkout = args[args.Length - 1];
            Directory.CreateDirectory(Path.Combine(checkout, ".git"));
            Directory.CreateDirectory(Path.Combine(checkout, "src"));
            File.WriteAllText(Path.Combine(checkout, "package.json"),
                "{\"name\":\"vencord\",\"packageManager\":\"pnpm@10.11.0\",\"scripts\":{\"build\":\"x\",\"inject\":\"x\",\"uninject\":\"x\"}}");
            File.WriteAllText(Path.Combine(checkout, "checkout.txt"), "clone conservé");
            File.AppendAllText(Path.Combine(folder, "git-setup.log"), "clone\n");
            return 0;
        }
        if (tool == "git" && args[0] != "--version")
        {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(folder), "git-setup.log"), args[0] + "\n");
            return 17;
        }
        if (tool == "npm" && String.Join(" ", args) == "install --global pnpm@10.11.0")
        {
            File.WriteAllText(Path.Combine(folder, "pnpm-réparé.txt"), args[2]);
            return 0;
        }
        if (tool == "pnpm")
        {
            bool checkout = File.Exists(Path.Combine(folder, "checkout.txt"));
            bool fixedVersion = checkout && File.Exists(Path.Combine(Path.GetDirectoryName(folder), "pnpm-réparé.txt"));
            File.AppendAllText(Path.Combine(folder, "pnpm-setup.log"), args[0] + "\n");
            if (args[0] == "--version") { Console.WriteLine(fixedVersion ? "10.11.0" : "10.9.0"); return 0; }
            if (fixedVersion && args[0] == "install") Directory.CreateDirectory(Path.Combine(folder, "node_modules"));
            return fixedVersion ? 0 : 18;
        }
        if (args[0] != "--version") return 19;
        Console.WriteLine(tool == "node" ? "v22.14.0" : "git version 2.50.0");
        return 0;
    }

    private static int Install(string[] args)
    {
        if (args.Length != 3 || (args[0] != "--install" && args[0] != "--uninstall") || args[1] != "--location") return 5;
        string folder = args[2];
        File.WriteAllText(Path.Combine(folder, "installer-ran.txt"), args[0]);
        File.AppendAllText(Path.Combine(folder, "installer-launches.txt"), "1\n");
        if (File.Exists(Path.Combine(folder, "installer-no-change"))) return 0;

        string resources = Path.Combine(folder, "app-1.0.0", "resources");
        string archive = Path.Combine(resources, "app.asar");
        string backup = Path.Combine(resources, "_app.asar");
        if (args[0] == "--uninstall")
        {
            string temp = archive + ".tmp";
            File.Move(archive, temp);
            if (File.Exists(Path.Combine(folder, "fail-uninstall"))) return 14;
            File.Move(backup, archive);
            File.Delete(temp);
            return 0;
        }
        File.Move(archive, backup);
        string patcher = Path.Combine(Environment.GetEnvironmentVariable("VENCORD_USER_DATA_DIR"), "dist", "patcher.js");
        if (File.Exists(Path.Combine(folder, "fail-install")))
        {
            File.WriteAllBytes(archive, FixtureAsar.Shim(Path.Combine(folder, "other", "patcher.js")));
            return 13;
        }
        File.WriteAllBytes(archive, FixtureAsar.Shim(patcher));
        return 0;
    }

    private static int Restart(string folder, string[] args)
    {
        if (args.Length != 2 || args[0] != "--processStart" || Path.GetFileName(args[1]) != args[1]) return 6;
        File.WriteAllText(Path.Combine(folder, "restarted.txt"), args[1]);
        File.AppendAllText(Path.Combine(folder, "restart-launches.txt"), "1\n");
        if (File.Exists(Path.Combine(folder, "fixture-activate-hidden")))
        {
            using (var relay = Process.Start(new ProcessStartInfo(Path.Combine(folder, "app-1.0.0", args[1]), "--show-existing")
                { UseShellExecute = false, CreateNoWindow = true }))
                return relay.WaitForExit(5000) ? relay.ExitCode : 20;
        }
        if (File.Exists(Path.Combine(folder, "fail-restart"))) return 0;
        string delay = Path.Combine(folder, "restart-delay.txt");
        if (File.Exists(delay)) Thread.Sleep(Int32.Parse(File.ReadAllText(delay)));
        if (File.Exists(Path.Combine(folder, "hold-restart")))
        {
            var elapsed = Stopwatch.StartNew();
            while (!File.Exists(Path.Combine(folder, "release-restart")) && elapsed.ElapsedMilliseconds < 12000) Thread.Sleep(30);
            if (!File.Exists(Path.Combine(folder, "release-restart"))) return 21;
        }
        using (Process.Start(new ProcessStartInfo(Path.Combine(folder, "app-1.0.0", args[1]))
        {
            UseShellExecute = false, CreateNoWindow = true
        })) { }
        return 0;
    }
}
