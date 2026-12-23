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

    // Optional XInput 1.4 extension used by SDL. A slot number alone cannot
    // associate a HID receiver with the right controller.
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    internal struct Capabilities
    {
        [FieldOffset(20)] public ushort Vendor;
        [FieldOffset(22)] public ushort Product;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("xinput1_4.dll", EntryPoint="#108", ExactSpelling=true)]
    static extern uint GetCapabilitiesEx(uint reserved, uint index, uint flags, out Capabilities caps);

    static bool Kp70C(uint index)
    {
        try { return GetCapabilitiesEx(1,index,0,out var c) == 0 && c.Vendor == 0x20bc && c.Product == 0x5174; }
        catch (EntryPointNotFoundException) { return false; }
    }

    internal static string? ReceiverSlot(IEnumerable<BatteryDevice> devices, int receiverCount)
    {
        var matches = devices.Where(d => d.Kind == DeviceKind.Gamepad && d.Name == "BETOP KP70").ToArray();
        return receiverCount == 1 && matches.Length == 1 && !matches[0].HasReading ? matches[0].Id : null;
    }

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
                if (Decode(index, result, battery) is { } pad)
                    devices.Add(Kp70C(index) ? pad with {Name="BETOP KP70",Connection=Connection.Device} : pad);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }
}
