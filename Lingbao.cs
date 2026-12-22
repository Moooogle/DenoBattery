using System.Runtime.InteropServices;

namespace DenoBattery;

static partial class DeviceReader
{
    // GetFeature alone can replay a stale cache. A freshly plugged receiver
    // has an empty cache until the documented device-info request is sent.
    static bool EmptyCache(byte[] b) => b.Length == 33 && b[0] is 0 or 15 && b.Skip(1).All(x => x == 0);
    static bool LingbaoIdentity(byte[] b) => b.Length == 33 && b[0] == 15 &&
        b.AsSpan(7,4).SequenceEqual("M536"u8) && b.AsSpan(13,2).SequenceEqual("LX"u8);

    internal static BatteryDevice LingbaoSample(UsbTarget target, Func<byte[]?> get, Func<byte[],bool> refresh, Action<int>? delay = null)
    {
        var missing = target.Reading(null);
        if (get() is not { } cached ||
            !LingbaoIdentity(cached) && !(target.LingbaoLayout && EmptyCache(cached))) return missing;
        var query = new byte[33];
        query[0] = 15; query[1] = 1; query[2] = 0x30; query[4] = query[5] = 1;
        if (!refresh(query)) return missing;
        var sample = get();
        // Give the receiver time to replace its old reply. Never re-send.
        for (int i = 0; i < 3 && sample != null && (EmptyCache(sample) || sample.SequenceEqual(cached)); i++)
        {
            delay?.Invoke(40);
            sample = get();
        }
        if (sample == null || !LingbaoIdentity(sample) ||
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
        return LingbaoSample(target,Read,request => HidD_SetFeature(handle,request,request.Length),Thread.Sleep);
    }

    [DllImport("hid.dll",ExactSpelling = true)]
    static extern int HidP_GetValueCaps(int type, out BatteryCaps caps, ref ushort count, nint data);
}
