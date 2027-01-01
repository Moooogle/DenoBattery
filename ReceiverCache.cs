using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace DenoBattery;

// Persist only the percentage for a recognized receiver interface. A cold start
// never creates an online mouse from saved data or enumerates old receivers.
static class ReceiverCache
{
    private const string Path = @"HKEY_CURRENT_USER\Software\DenoBattery\Receivers";

    // Older entries for this mouse may have come from an unreliable B5 reply.
    // The stored percentage alone cannot identify the original source.
    internal static string CacheIdentity(BatteryDevice device) =>
        device.Kind == DeviceKind.Mouse && UsbProfiles.HardwareId(device.Id) == "2B89:0043"
            ? device.Id + ":standard-v2" : device.Id;

    [SupportedOSPlatform("windows")]
    public static void RestoreOrSave(BatteryDevice[] raw, ReadingHistory history, long now)
    {
        foreach (var device in raw)
        {
            if (device.Connection != Connection.Receiver || device.Kind is DeviceKind.Earbuds or DeviceKind.SharedReceiver ||
                UsbProfiles.HardwareId(device.Id)=="1A2C:8FFF") continue;
            try
            {
                using var hash = SHA256.Create();
                string key = BitConverter.ToString(hash.ComputeHash(
                    Encoding.UTF8.GetBytes(CacheIdentity(device).ToUpperInvariant()))).Replace("-", "");
                // A negative value keeps estimates distinguishable from exact readings across restarts.
                if (device.Percent is int percent)
                {
                    int level = device.Estimated ? -1 - percent : percent;
                    if (Registry.GetValue(Path, key, null) is not int saved || saved != level)
                        Registry.SetValue(Path, key, level, RegistryValueKind.DWord);
                }
                else if (Registry.GetValue(Path, key, null) is int old && old is >= -101 and <= 100)
                    history.Restore(device with { Estimated = old < 0 }, old < 0 ? -1 - old : old, now);
            }
            catch (Exception ex) when (LoginStartup.RegistryError(ex)) { }
        }
    }
}
