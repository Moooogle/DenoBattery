using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DenoBattery;

static partial class DeviceReader
{
    // HIDP_VALUE_CAPS in hidpi.h. Reject ranges and arrays: only a single scalar
    // battery value is safe to interpret without knowing the vendor's layout.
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

        public readonly bool Valid => (Page == 6 && Usage == 0x20 || Page == 0x85 &&
            (Usage == 0x66 || Usage == 0x64 && Max == 100)) &&
            Alias == 0 && Range == 0 && Absolute == 1 && Count == 1 && Bits is >= 7 and <= 16 &&
            Min == 0 && (Max == 100 || Max == 255 && Bits >= 8);
        public readonly bool Remaining => Page == 0x85 && Usage == 0x66;
        public readonly bool HasMode(BatteryCaps mode) =>
            Remaining && mode.Page == 0x85 && mode.Usage == 0x2c &&
            mode.Report == Report && mode.Link == Link && mode.Alias == 0 && mode.Range == 0 &&
            mode.Absolute == 1 && mode.Count == 1 && mode.Bits is >= 2 and <= 16 &&
            mode.Min == 0 && mode.Max >= 2 && mode.Max < (1 << mode.Bits);

        public readonly int? Percent(uint value, uint? mode = null)
        {
            if (!Valid || value > Max) return null;
            // HID Power Devices 4.2.3–4.2.5: only mode 2 is a percentage.
            // A logical maximum of 255 says nothing about capacity units.
            if (Remaining) return mode == 2 && value <= 100 ? (int)value : null;
            return ((int)value * 100 + Max / 2) / Max;
        }
    }

    internal static bool StandardCollection(int page, int usage, DeviceKind kind) =>
        page >= 0xff00 || page == 12 && usage == 1 || page == 6 && usage == 0x20 || page == 0x85 ||
        page == 1 && (kind == DeviceKind.Keyboard && usage == 6 || kind == DeviceKind.Mouse && usage == 2);

    internal const int InputReport = 0, FeatureReport = 2;
    const int HidSuccess = 0x110000;
    static bool BatteryField(nint data, int type, out BatteryCaps value)
    {
        bool Find(ushort page, ushort usage, out BatteryCaps item)
        {
            ushort count = 1;
            return HidP_GetSpecificValueCaps(type, page, 0, usage, out item, ref count, data) == HidSuccess &&
                count == 1 && item.Page == page && item.Usage == usage && item.Valid;
        }
        // RelativeStateOfCharge is already expressed as a percentage.
        // Do not scale a 0..255 value or use AbsoluteStateOfCharge here.
        if (Find(0x85, 0x64, out value) || Find(6, 0x20, out value)) return true;
        if (!Find(0x85, 0x66, out value)) return false;
        ushort count = 1;
        return HidP_GetSpecificValueCaps(type, 0x85, value.Link, 0x2c, out var mode, ref count, data) == HidSuccess &&
            count == 1 && value.HasMode(mode);
    }

    static IEnumerable<int> BatterySources(SafeFileHandle handle, HidPort port)
    {
        if (!HidD_GetPreparsedData(handle, out var data)) yield break;
        try
        {
            if (port.Feature is >= 2 and <= 256 && BatteryField(data, FeatureReport, out _)) yield return FeatureReport;
            // Only request a discrete battery snapshot. Never open a keyboard
            // or mouse input stream, or interpret generic key/button reports.
            if (port.Page != 1 && port.Input is >= 2 and <= 256 && BatteryField(data, InputReport, out _))
                yield return InputReport;
        }
        finally { HidD_FreePreparsedData(data); }
    }

    internal static UsbTarget? StandardTarget(string code, BatteryDevice input,
        IEnumerable<(HidPort Port, int Type)> sources)
    {
        var valid = sources.Where(x => StandardCollection(x.Port.Page,x.Port.Usage,input.Kind) &&
            (x.Type == FeatureReport && x.Port.Feature is >= 2 and <= 256 ||
             x.Type == InputReport && x.Port.Page != 1 && x.Port.Input is >= 2 and <= 256)).ToArray();
        var features = valid.Where(x => x.Type == FeatureReport).ToArray();
        var best = features.Length > 0 ? features : valid;
        if (best.Length != 1) return null;
        return new(code, new(BatteryProtocol.StandardHid, input.Name, input.Kind), best[0].Port,
            InputId: input.Id, StandardInput: best[0].Type == InputReport);
    }

    // This path never opens an output stream and never calls HidD_SetFeature.
    static BatteryDevice[] ReadStandard(UsbTarget target, ProbeObservation observation)
    {
        BatteryDevice[] Miss(ProbeIssue issue) { observation.Fail(issue); return []; }
        using var handle = CreateFileW(target.Port.Path, 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid) return Miss(ProbeIssue.OpenFailed);
        if (!HidD_GetPreparsedData(handle, out var data)) return Miss(ProbeIssue.Descriptor);
        try
        {
            int type = target.StandardInput ? InputReport : FeatureReport;
            if (target.InputId == null || HidP_GetCaps(data, out var caps) != HidSuccess ||
                caps.InputLength != target.Port.Input || caps.FeatureLength != target.Port.Feature ||
                !target.Port.Is(caps.UsagePage, caps.Usage) || !BatteryField(data, type, out var field)) return Miss(ProbeIssue.Descriptor);
            int length = target.StandardInput ? caps.InputLength : caps.FeatureLength;
            if (length is < 2 or > 256 || target.StandardInput && caps.UsagePage == 1) return Miss(ProbeIssue.Descriptor);
            var report = new byte[length];
            report[0] = field.Report;
            bool read = target.StandardInput ? HidD_GetInputReport(handle, report, length) : HidD_GetFeature(handle, report, length);
            if (!read) return Miss(ProbeIssue.ReadFailed);
            observation.Observe(length,ProbeReply.Rejected);
            if (report[0] != field.Report) return [];
            uint? mode = null;
            if (field.Remaining)
            {
                if (HidP_GetUsageValue(type,field.Page,field.Link,0x2c,out uint units,
                    data,report,(uint)report.Length) != HidSuccess) return [];
                mode = units;
            }
            if (HidP_GetUsageValue(type, field.Page, field.Link, field.Usage, out uint value,
                    data, report, (uint)report.Length) != HidSuccess || field.Percent(value,mode) is not int level) return [];
            observation.Observe(length,ProbeReply.Matched);
            return [new(target.InputId, target.Profile.Model, target.Profile.Kind, level,
                Estimated: !field.Remaining && field.Max != 100)];
        }
        finally { HidD_FreePreparsedData(data); }
    }

    [DllImport("hid.dll", ExactSpelling = true)] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetInputReport(SafeFileHandle handle, [In, Out] byte[] buffer, int size);

    [DllImport("hid.dll", ExactSpelling = true)]
    static extern int HidP_GetSpecificValueCaps(int type, ushort page, ushort link, ushort usage,
        out BatteryCaps caps, ref ushort count, nint data);
    [DllImport("hid.dll", ExactSpelling = true)]
    static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage,
        out uint value, nint data, byte[] report, uint length);
}
