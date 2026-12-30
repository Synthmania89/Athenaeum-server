using System.Diagnostics;
using System.Net.Sockets;

namespace AthenaeumServer;

public static class StartupFailure
{
    public static void Report(Exception ex)
    {
        var hint = Hint(ex);
        var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} Athenaeum Server could not start.{Environment.NewLine}" +
                   (hint != null ? $"{hint}{Environment.NewLine}{Environment.NewLine}" : "") + ex;
        // Next to the machine configuration (where the installers look), and next to the program for portable runs.
        try { File.WriteAllText(Hosting.ServerConfig.StateFile("startup-error.txt"), text); } catch { }
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "startup-error.txt"), text); } catch { }
        try { Serilog.Log.Fatal(ex, "Startup failed. {Hint}", hint); } catch { }
        try { Console.Error.WriteLine(text); } catch { }
        if (OperatingSystem.IsWindows())
        {
            try { EventLog.WriteEntry(".NET Runtime", "AthenaeumServer: " + text, EventLogEntryType.Error, 1000); } catch { }
        }
    }

    private static string? Hint(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is Data.DatabaseUpdateException) return e.Message;
            if (e is SocketException { SocketErrorCode: SocketError.AccessDenied })
                return "The port is refused by Windows. Hyper-V / Docker Desktop / WSL reserve port ranges: run " +
                       "'netsh int ipv4 show excludedportrange protocol=tcp' and pick a port outside them (Urls in " + Hosting.ServerConfig.FilePath + ", or run the installer again).";
            if (e is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse } || e.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
                return "Another program already uses this port. Change Urls in " + Hosting.ServerConfig.FilePath + ".";
            if (e is UnauthorizedAccessException) return "Access denied to a folder: check DataDir in " + Hosting.ServerConfig.FilePath + " and that the service account can write there.";
            if (e is InvalidOperationException && e.Message.Contains("TokenSecret")) return e.Message;
            if (e is DirectoryNotFoundException or IOException && e.Message.Contains("drive", StringComparison.OrdinalIgnoreCase))
                return "The data folder is on a drive that does not exist: check DataDir in " + Hosting.ServerConfig.FilePath + ".";
            if (e is InvalidOperationException && e.Message.Contains("Failed to convert configuration value"))
                return Hosting.ServerConfig.FilePath + " or appsettings.json has a value of the wrong type (see below).";
        }
        return null;
    }
}
