using System.Runtime.Versioning;
using Microsoft.Win32;

namespace AthenaeumServer.Hosting;

/// <summary>
/// The registry side of a Windows install, shared by the .exe and .msi installers:
/// HKLM\Software\Athenaeum Server holds where the program is and its last settings (the installers
/// read them to find an earlier install and to fill in their windows).
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsInstall
{
    public const string Key = @"Software\Athenaeum Server";
    private const string NsisUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AthenaeumServer";
    private const string ServiceKey = @"SYSTEM\CurrentControlSet\Services\" + Api.SystemAdmin.ServiceName;

    private static RegistryKey Hklm => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    /// <summary>Folder of the program the Windows service starts (an older install may live elsewhere).</summary>
    public static string? ServiceDir()
    {
        try
        {
            using var k = Hklm.OpenSubKey(ServiceKey);
            var image = k?.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            if (string.IsNullOrWhiteSpace(image)) return null;
            image = Environment.ExpandEnvironmentVariables(image.Trim());
            var exe = image.StartsWith('"') ? image[1..image.IndexOf('"', 1)] : image.Split(' ')[0];
            return Path.GetDirectoryName(exe);
        }
        catch { return null; }
    }

    /// <summary>"nsis" (setup.exe) or "msi".</summary>
    public static string? Installer()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try { using var k = Hklm.OpenSubKey(Key); return k?.GetValue("Installer") as string; } catch { return null; }
    }

    public static void WriteRegistry(string dataDir, int port, string baseUrl)
    {
        try
        {
            using var k = Hklm.CreateSubKey(Key);
            k.SetValue("InstallDir", AppContext.BaseDirectory.TrimEnd('\\'));
            k.SetValue("Version", Api.SystemEndpoints.Version);
            k.SetValue("DataDir", dataDir);
            k.SetValue("Port", port.ToString());
            k.SetValue("BaseUrl", baseUrl);
            k.SetValue("ConfigFile", ServerConfig.FilePath);
        }
        catch { /* not elevated: nothing to remember */ }
    }

    /// <summary>The .msi takes over a copy installed by the .exe installer: one Add/Remove Programs entry.</summary>
    public static void Adopt(Action<string> log)
    {
        try
        {
            using var hklm = Hklm;
            using (var k = hklm.OpenSubKey(NsisUninstallKey)) { if (k == null) return; }
            hklm.DeleteSubKeyTree(NsisUninstallKey, false);
            var uninstaller = Path.Combine(AppContext.BaseDirectory, "Uninstall.exe");
            if (File.Exists(uninstaller)) File.Delete(uninstaller);
            log(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "  copie de l'installateur .exe reprise par le paquet .msi" : "  copy of the .exe installer taken over by the .msi package");
        }
        catch { }
    }

    /// <summary>After an uninstall: no install left, but the last data folder, port and Base URL stay as defaults for a reinstall.</summary>
    public static void ForgetInstall()
    {
        try
        {
            using var k = Hklm.OpenSubKey(Key, writable: true);
            if (k == null) return;
            foreach (var name in new[] { "InstallDir", "Version", "Installer", "ProductCode" }) k.DeleteValue(name, false);
        }
        catch { }
    }
}
