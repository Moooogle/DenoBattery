using System.Runtime.InteropServices;

namespace DenoBattery;

// XInput reports four named levels, not a percentage. The user index is a
// transient slot and may be reused by a different controller on the next scan.
enum ChargeBand : byte { Empty, Low, Medium, Full }

static class Gamepads
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct Battery { public byte Type, Level; }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    static extern uint XInputGetBatteryInformation(uint index, byte deviceType, out Battery battery);

    internal static BatteryDevice? Decode(uint index, uint result, Battery battery)
    {
        if (result != 0 || index >= 4 || battery.Type is not (1 or 2 or 3 or 255)) return null;
        ChargeBand? band = battery.Type is 2 or 3 && battery.Level <= 3 ? (ChargeBand)battery.Level : null;
        return new($"xinput:{index+1}", "", DeviceKind.Gamepad, null,
            battery.Type == 1 ? Connection.Wired : Connection.Device, Band: band);
    }

    internal static void AddConnected(List<BatteryDevice> devices)
    {
        try
        {
            for (uint index = 0; index < 4; index++)
            {
                uint result = XInputGetBatteryInformation(index, 0, out var battery);
                if (Decode(index, result, battery) is { } pad) devices.Add(pad);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }
}
