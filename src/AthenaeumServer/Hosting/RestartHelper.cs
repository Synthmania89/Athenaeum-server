using System.Diagnostics;
using AthenaeumServer.Api;
using Microsoft.Extensions.Hosting.Systemd;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace AthenaeumServer.Hosting;

/// <summary>Restart and shutdown from the dashboard, whatever runs the server (Windows service, systemd, Docker, console).</summary>
public static class RestartHelper
{
    /// <summary>Exit code that asks systemd (Restart=on-failure) or Docker to start the server again.</summary>
    public const int RestartExitCode = 75;

    public static string Mode =>
        WindowsServiceHelpers.IsWindowsService() ? "windows-service"
        : SystemdHelpers.IsSystemdService() || Environment.GetEnvironmentVariable("INVOCATION_ID") != null ? "systemd"
        : Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true" ? "container"
        : "process";

    public static bool IsService => Mode is "windows-service" or "systemd";

    public static void Restart(IHostApplicationLifetime life, ILogger log)
    {
        var mode = Mode;
        log.LogWarning("Restart requested from the dashboard ({Mode})", mode);
        switch (mode)
        {
            case "windows-service":
                // A hidden helper waits for the service to stop, then starts it again.
                var ps = $"Start-Sleep -Seconds 2; $s = Get-Service -Name '{SystemAdmin.ServiceName}'; " +
                         "try { $s.WaitForStatus('Stopped', '00:01:30') } catch { }; " +
                         $"Start-Service -Name '{SystemAdmin.ServiceName}'";
                Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"{ps}\"")
                { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
                break;
            case "systemd":
            case "container":
                Environment.ExitCode = RestartExitCode;
                break;
            default:
                SpawnSelf();
                break;
        }
        StopSoon(life);
    }

    public static void Shutdown(IHostApplicationLifetime life, ILogger log)
    {
        log.LogWarning("Shutdown requested from the dashboard ({Mode})", Mode);
        Environment.ExitCode = 0;
        StopSoon(life);
    }

    private static void StopSoon(IHostApplicationLifetime life) =>
        _ = Task.Run(async () => { await Task.Delay(700); life.StopApplication(); });

    /// <summary>Console run: a new copy of the program, told to wait until this one has exited.</summary>
    private static void SpawnSelf()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToList();
        for (var i = args.IndexOf("--wait-pid"); i >= 0; i = args.IndexOf("--wait-pid")) args.RemoveRange(i, Math.Min(2, args.Count - i));
        args.Add("--wait-pid");
        args.Add(Environment.ProcessId.ToString());
        var exe = Environment.ProcessPath!;
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
        // "dotnet AthenaeumServer.dll": the dll comes first.
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "AthenaeumServer.dll"));
        foreach (var a in args) psi.ArgumentList.Add(a);
        Process.Start(psi);
    }

    public static void WaitForParent(string[] args)
    {
        var i = Array.IndexOf(args, "--wait-pid");
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out var pid)) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(TimeSpan.FromSeconds(60));
        }
        catch (ArgumentException) { /* already gone */ }
        catch (InvalidOperationException) { }
        Thread.Sleep(300);
    }
}
