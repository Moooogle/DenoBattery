using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DenoBattery;

static partial class DeviceReader
{
    // HIDP_VALUE_CAPS in hidpi.h. Reject ranges and arrays: only a single scalar
    // Feature is safe to interpret without knowing the vendor's layout.
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    internal struct BatteryCaps
    {
        [FieldOffset(0)] public ushort Page;
        [FieldOffset(2)] public byte Report;
        [FieldOffset(3)] public byte Alias;
        [FieldOffset(6)] public ushort Link;
        [FieldOffset(12)] public byte Range;
        [FieldOffset(15)] public byte Absolute;
        [FieldOffset(18)] public ushort Bits;
        [FieldOffset(20)] public ushort Count;
        [FieldOffset(40)] public int Min;
        [FieldOffset(44)] public int Max;
        [FieldOffset(56)] public ushort Usage;

        public readonly bool Valid => (Page == 6 && Usage == 0x20 || Page == 0x85 && Usage == 0x66) &&
            Alias == 0 && Range == 0 && Absolute == 1 && Count == 1 && Bits is >= 7 and <= 16 &&
            Min == 0 && (Max == 100 || Max == 255 && Bits >= 8);
        public readonly int? Percent(uint value) =>
            Valid && value <= Max ? ((int)value * 100 + Max / 2) / Max : null;
    }

    internal static bool StandardCollection(int page, int usage, DeviceKind kind) =>
        kind is DeviceKind.Keyboard or DeviceKind.Mouse &&
        (page == 1 && usage == (kind == DeviceKind.Mouse ? 2 : 6) || page >= 0xff00);

    const int FeatureReport = 2;
    const int HidSuccess = 0x110000;
    static bool BatteryField(nint data, out BatteryCaps value)
    {
        bool Find(ushort page, ushort usage, out BatteryCaps item)
        {
            ushort count = 1;
            return HidP_GetSpecificValueCaps(FeatureReport, page, 0, usage, out item, ref count, data) == HidSuccess &&
                count == 1 && item.Page == page && item.Usage == usage && item.Valid;
        }
        bool strength = Find(6, 0x20, out value);
        bool charge = Find(0x85, 0x66, out var alternate);
        if (charge) value = alternate;
        return strength != charge;
    }

    static bool HasBattery(SafeFileHandle handle)
    {
        if (!HidD_GetPreparsedData(handle, out var data)) return false;
        try { return BatteryField(data, out _); }
        finally { HidD_FreePreparsedData(data); }
    }

    // This path never opens an output stream and never calls HidD_SetFeature.
    static BatteryDevice[] ReadStandard(UsbTarget target)
    {
        using var handle = CreateFileW(target.Port.Path, 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid || !HidD_GetPreparsedData(handle, out var data)) return [];
        try
        {
            if (target.InputId == null || HidP_GetCaps(data, out var caps) != HidSuccess ||
                caps.FeatureLength != target.Port.Feature || caps.FeatureLength is < 2 or > 256 ||
                !target.Port.Is(caps.UsagePage, caps.Usage) || !BatteryField(data, out var field)) return [];
            var report = new byte[caps.FeatureLength];
            report[0] = field.Report;
            if (!HidD_GetFeature(handle, report, report.Length) || report[0] != field.Report ||
                HidP_GetUsageValue(FeatureReport, field.Page, field.Link, field.Usage, out uint value,
                    data, report, (uint)report.Length) != HidSuccess || field.Percent(value) is not int level) return [];
            return [new(target.InputId, target.Profile.Model, target.Profile.Kind, level, Estimated: field.Max != 100)];
        }
        finally { HidD_FreePreparsedData(data); }
    }

    [DllImport("hid.dll", ExactSpelling = true)]
    static extern int HidP_GetSpecificValueCaps(int type, ushort page, ushort link, ushort usage,
        out BatteryCaps caps, ref ushort count, nint data);
    [DllImport("hid.dll", ExactSpelling = true)]
    static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage,
        out uint value, nint data, byte[] report, uint length);
}
