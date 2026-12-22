using Microsoft.Win32.SafeHandles;

namespace DenoBattery;

static partial class DeviceReader
{
    // The family uses the same 08/02 status command in 21- and 64-byte
    // envelopes. This collection must prove its own report size in both
    // directions. No initialization, writes to alternate ports or retries.
    internal static UsbTarget? DragonflyTarget(BatteryDevice mouse, HidPort[] ports)
    {
        const string model = "Dragonfly F1 V2 Pro+";
        if (mouse.Kind != DeviceKind.Mouse || mouse.Name != "VGN " + model || mouse.Connection != Connection.Dongle ||
            UsbProfiles.SharedInput("391D:1A37", mouse.Id, ports) != mouse ||
            ports.Count(p => p.Is(0xff04,1)) != 1 ||
            ports.Count(p => p.Is(0xff01,1) && p.Duplex(0) && p.Feature == 8) != 1 ||
            ports.Count(p => p.Is(0xff02,1) && p.Input == 4 && p.Output == 0 && p.Feature == 0) != 1) return null;
        var control = ports.Single(p => p.Is(0xff04,1));
        if (!control.Product.Equals(model,StringComparison.OrdinalIgnoreCase)) return null;
        return new("391D:1A37",new(BatteryProtocol.DragonflyStatus,mouse.Name),control,InputId:mouse.Id);
    }

    internal static bool DragonflyField(BatteryCaps field) =>
        field.Report == 8 && field.Bits == 8 && field.Count == 20 && field.Range == 0 && field.Alias == 0;

    static bool DragonflyReports(SafeFileHandle handle)
    {
        if (!HidD_GetPreparsedData(handle,out var data)) return false;
        try
        {
            bool Report(int type)
            {
                ushort count = 1;
                return HidP_GetValueCaps(type,out var field,ref count,data) == HidSuccess &&
                    count == 1 && DragonflyField(field);
            }
            return HidP_GetCaps(data,out var caps) == HidSuccess && caps.UsagePage == 0xff04 && caps.Usage == 1 &&
                caps.InputLength == 21 && caps.OutputLength == 21 && caps.FeatureLength == 0 &&
                caps.InputButtons == 0 && caps.InputValues == 1 && caps.OutputButtons == 0 && caps.OutputValues == 1 &&
                Report(InputReport) && Report(1);
        }
        finally { HidD_FreePreparsedData(data); }
    }
}
