using System.Runtime.Versioning;
using Microsoft.Win32;

namespace DenoBattery;

[SupportedOSPlatform("windows")]
static class LoginStartup
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "DenoBattery";
    private const string Preferences = @"Software\DenoBattery";

    public static bool Enabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(Run);
                return key?.GetValue(Name) is string;
            }
            catch (Exception e) when (RegistryError(e)) { return false; }
        }
    }

    // A portable build must follow a move, but respect a manually removed entry.
    public static bool Configure(bool? choice = null)
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        string? path = process.MainModule?.FileName;
        if (path == null || Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            using var settings = Registry.CurrentUser.CreateSubKey(Preferences);
            using var key = Registry.CurrentUser.CreateSubKey(Run);
            if (choice == null && settings.GetValue("StartupConfigured") != null && key.GetValue(Name) == null)
                return true;
            if (choice == false)
                key.DeleteValue(Name, false);
            else
                key.SetValue(Name, $"\"{path}\"");
            settings.SetValue("StartupConfigured", 1);
            return true;
        }
        catch (Exception e) when (RegistryError(e)) { return false; }
    }

    public static bool RegistryError(Exception e) =>
        e is IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
