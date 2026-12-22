using System.Runtime.InteropServices;

namespace DenoBattery;

static partial class DeviceReader
{
    // GetFeature alone can return a stale cache. Only a known M536/LX reply
    // authorizes the captured device-info request. A cold, empty cache cannot.
    static bool LingbaoIdentity(byte[] b) => b.Length == 33 && b[0] == 15 &&
        b.AsSpan(7,4).SequenceEqual("M536"u8) && b.AsSpan(13,2).SequenceEqual("LX"u8);

    internal static BatteryDevice LingbaoSample(UsbTarget target, Func<byte[]?> get, Func<byte[],bool> refresh)
    {
        var missing = target.Reading(null);
        if (get() is not { } cached || !LingbaoIdentity(cached)) return missing;
        var query = new byte[33];
        query[0] = 15; query[1] = 1; query[2] = 0x30; query[4] = query[5] = 1;
        if (!refresh(query) || get() is not { } sample || !LingbaoIdentity(sample) ||
            sample[19] != 0 || sample[18] is 0 or > 100) return missing;
        // A sleeping receiver can return the last valid sample indefinitely.
        bool live = sample[3] == 0 && sample[21] == 1 && !sample.SequenceEqual(cached);
        return target.Reading(sample[18]) with {Age = live ? ReadingAge.Current : ReadingAge.Historical};
    }

    internal static bool LingbaoField(BatteryCaps field) =>
        field.Report == 15 && field.Bits == 8 && field.Count == 32 && field.Range == 0 && field.Alias == 0;

    static BatteryDevice ReadLingbao(UsbTarget target)
    {
        using var handle = CreateFileW(target.Port.Path,0,3,0,3,0,0);
        if (handle.IsInvalid || !HidD_GetPreparsedData(handle,out var data)) return target.Reading(null);
        try
        {
            ushort count = 1;
            if (HidP_GetCaps(data,out var caps) != HidSuccess || caps.FeatureButtons != 0 || caps.FeatureValues != 1 ||
                caps.FeatureLength != 33 || caps.UsagePage != 0xff00 || caps.Usage != 1 ||
                HidP_GetValueCaps(FeatureReport,out var field,ref count,data) != HidSuccess ||
                count != 1 || !LingbaoField(field)) return target.Reading(null);
        }
        finally { HidD_FreePreparsedData(data); }
        byte[]? Read()
        {
            var buffer = new byte[33];
            buffer[0] = 15;
            return HidD_GetFeature(handle,buffer,buffer.Length) ? buffer : null;
        }
        return LingbaoSample(target,Read,request => HidD_SetFeature(handle,request,request.Length));
    }

    [DllImport("hid.dll",ExactSpelling = true)]
    static extern int HidP_GetValueCaps(int type, out BatteryCaps caps, ref ushort count, nint data);
}
