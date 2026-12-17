using System.Runtime.InteropServices;

namespace DenoBattery;

// Classic Bluetooth only. Never start discovery or treat a remembered device
// as connected. The Bluetooth class contains service bits above the device type.
static class HeadsetReader
{
    internal static bool IsHeadset(uint deviceClass, bool connected) =>
        connected && (deviceClass & 0x1FFC) is 0x0404 or 0x0408 or 0x0418;

    public static void AddConnected(List<BatteryDevice> devices)
    {
        var search = new Search { Size = Marshal.SizeOf<Search>(), Connected = 1 };
        var info = new Device { Size = Marshal.SizeOf<Device>() };
        nint cursor;
        try { cursor = BluetoothFindFirstDevice(ref search, ref info); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return; // Windows editions without the Bluetooth stack.
        }
        if (cursor == 0) return;
        try
        {
            do
            {
                if (!IsHeadset(info.Class, info.Connected != 0)) continue;
                string name = info.Name?.Trim() ?? "";
                devices.Add(new($"headset:{info.Address:X12}", name, DeviceKind.Earbuds, null));
            }
            while (BluetoothFindNextDevice(cursor, ref info));
        }
        finally { BluetoothFindDeviceClose(cursor); }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Search
    {
        public int Size, Authenticated, Remembered, Unknown, Connected, Inquiry;
        public byte Timeout;
        public nint Radio;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct Device
    {
        public int Size;
        public ulong Address;
        public uint Class;
        public int Connected, Remembered, Authenticated;
        // Two SYSTEMTIME fields, each 16 bytes.
        public Guid LastSeen, LastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string? Name;
    }

    [DllImport("bthprops.cpl", ExactSpelling = true)]
    private static extern nint BluetoothFindFirstDevice(ref Search search, ref Device info);
    [DllImport("bthprops.cpl", ExactSpelling = true)]
    private static extern bool BluetoothFindNextDevice(nint cursor, ref Device info);
    [DllImport("bthprops.cpl", ExactSpelling = true)]
    private static extern bool BluetoothFindDeviceClose(nint cursor);
}
