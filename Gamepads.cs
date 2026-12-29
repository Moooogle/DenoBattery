using System.Runtime.InteropServices;
#if NETFRAMEWORK
using Windows.Gaming.Input;
using Windows.System.Power;
#endif

namespace DenoBattery;

// XInput reports four named levels, not a percentage. The user index is a
// transient slot and may be reused by a different controller on the next scan.
enum ChargeBand : byte { Empty, Low, Medium, Full, Critical }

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

    static Capabilities Identity(uint index)
    {
        try { return GetCapabilitiesEx(1,index,0,out var c) == 0 ? c : default; }
        catch (EntryPointNotFoundException) { return default; }
    }

    internal static int? CapacityPercent(int? remaining,int? full) =>
        full is > 0 && remaining is >= 0 && remaining.Value <= full.Value
            ? (int)((100L * remaining.Value + full.Value / 2) / full.Value) : null;

    internal static BatteryDevice? FromReport(BatteryDevice pad,int? remaining,int? full,int? design,int? rate)
    {
        if (pad.Kind != DeviceKind.Gamepad || pad.HasReading || pad.Name.Length != 0 ||
            CapacityPercent(remaining,full) is not int value) return null;
        // Windows synthesizes 10/40/70/100 on controllers without detailed reporting.
        if (design == null && rate == null)
        {
            ChargeBand? band = value switch {
                10 => ChargeBand.Critical, 40 => ChargeBand.Low,
                70 => ChargeBand.Medium, 100 => ChargeBand.Full, _ => null
            };
            return band.HasValue && 100L * remaining == value * (long?)full
                ? pad with {Band=band,Connection=Connection.Device} : null;
        }
        return pad with {Percent=value,Connection=Connection.Device,Estimated=true};
    }

    // XInput's Wired result has no valid battery band. Windows.Gaming.Input
    // can expose a separate battery report. Never associate by list order.
    internal static bool SamePad(Capabilities slot,ushort vendor,ushort product) =>
        vendor != 0 && product != 0 && slot.Vendor == vendor && slot.Product == product &&
        (vendor,product) != (0x20bc,0x5174);

#if NETFRAMEWORK
    static BatteryDevice? WindowsLevel(uint index, Capabilities slot,BatteryDevice pad)
    {
        if (Gamepad.Gamepads.Count != 1) return null;
        var only = Gamepad.Gamepads[0];
        var raw = RawGameController.FromGameController(only);
        if (raw == null || !SamePad(slot,raw.HardwareVendorId,raw.HardwareProductId)) return null;
        var report = only.TryGetBatteryReport();
        if (report == null || report.Status is not (BatteryStatus.Charging or BatteryStatus.Discharging or BatteryStatus.Idle) ||
            FromReport(pad,report.RemainingCapacityInMilliwattHours,report.FullChargeCapacityInMilliwattHours,
                report.DesignCapacityInMilliwattHours,report.ChargeRateInMilliwatts) is not { } value ||
            Gamepad.Gamepads.Count != 1 || !ReferenceEquals(Gamepad.Gamepads[0],only) ||
            !SamePad(Identity(index),raw.HardwareVendorId,raw.HardwareProductId)) return null;
        for (uint i=0;i<4;i++)
        {
            var current = Decode(i,XInputGetBatteryInformation(i,0,out var state),state);
            if (i == index ? current is not {HasReading:false} : current != null) return null;
        }
        return value;
    }
#endif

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
            int start = devices.Count;
            uint slot = 0;
            Capabilities identity = default;
            for (uint index = 0; index < 4; index++)
            {
                uint result = XInputGetBatteryInformation(index, 0, out var battery);
                if (Decode(index, result, battery) is { } pad)
                {
                    slot = index;
                    identity = Identity(index);
                    devices.Add(identity is {Vendor:0x20bc,Product:0x5174}
                        ? pad with {Name="BETOP KP70",Connection=Connection.Device} : pad);
                }
            }
#if NETFRAMEWORK
            if (devices.Count == start + 1 && devices[start] is {HasReading:false,Name:""} single &&
                identity.Vendor != 0 && identity.Product != 0)
            {
                try
                {
                    if (WindowsLevel(slot,identity,single) is { } reading)
                        devices[start] = reading;
                }
                catch (Exception) { } // Optional Windows API or device became unavailable.
            }
#endif
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }
}
