using System.Runtime.InteropServices;
using System.Diagnostics;

namespace DenoBattery;

static partial class DeviceReader
{
    // GetFeature alone can replay a stale cache. A freshly plugged receiver
    // has an empty cache until the documented device-info request is sent.
    static bool EmptyCache(byte[] b) => b.Length == 33 && b[0] is 0 or 15 && b.Skip(1).All(x => x == 0);
    static bool LingbaoIdentity(byte[] b) => b.Length == 33 && b[0] == 15 &&
        b.AsSpan(7,4).SequenceEqual("M536"u8) && b.AsSpan(13,2).SequenceEqual("LX"u8);

    static bool LingbaoLevel(byte[] b) => LingbaoIdentity(b) && b[2] == 0x30 && b[3] is 0 or 2 &&
        b[19] == 0 && b[18] is > 0 and <= 100;

    internal static bool LingbaoRefresh(UsbTarget target, Func<bool> send, long now)
    {
        if (!send()) return false;
        RecordRequest(target,now);
        return true;
    }

    internal static BatteryDevice LingbaoSample(UsbTarget target, Func<byte[]?> get, Func<byte[],bool> refresh, Action<int>? delay = null)
    {
        var missing = target.Reading(null);
        var query = new byte[33];
        query[0] = 15; query[1] = 1; query[2] = 0x30; query[4] = query[5] = 1;
        bool Pending(byte[]? b) => b == null || b.SequenceEqual(query) ||
            (b.Length == 33 && b[0] == 15 && b[2] == 0x30 && b[3] == 1);
        // The first GET can already be busy or echo a pending driver
        // request. Wait for identity before issuing any request of our own.
        var cached = get();
        for (int attempt = 0; attempt < 3 && Pending(cached); attempt++)
        {
            delay?.Invoke(100);
            cached = get();
        }
        if (cached == null || Pending(cached) ||
            !LingbaoIdentity(cached) && !(target.LingbaoLayout && EmptyCache(cached))) return missing;
        var last = LingbaoLevel(cached)
            ? target.Reading(cached[18]) with { Age = ReadingAge.Historical } : missing;
        if (!refresh(query)) return last;
        // A busy reply or an echoed request can precede the actual status.
        // Retry GET only, at the driver's 100 ms interval, never repeat SET.
        for (int attempt = 0; attempt <= 3; attempt++)
        {
            if (attempt > 0) delay?.Invoke(100);
            var sample = get();
            if (sample == null || Pending(sample) || EmptyCache(sample) || sample.SequenceEqual(cached)) continue;
            if (!LingbaoIdentity(sample) || sample[2] != 0x30) return missing;
            if (!LingbaoLevel(sample)) return last;
            bool live = sample[3] == 0 && sample[21] == 1;
            return target.Reading(sample[18]) with {Age = live ? ReadingAge.Current : ReadingAge.Historical};
        }
        return last;
    }

    internal static bool LingbaoField(BatteryCaps field) =>
        field.Report == 15 && field.Bits == 8 && field.Count == 32 && field.Range == 0 && field.Alias == 0;

    static BatteryDevice ReadLingbao(UsbTarget target, ProbeObservation observation)
    {
        BatteryDevice Miss(ProbeIssue issue) { observation.Fail(issue); return target.Reading(null); }
        using var handle = CreateFileW(target.Port.Path,0,3,0,3,0,0);
        if (handle.IsInvalid) return Miss(ProbeIssue.OpenFailed);
        if (!HidD_GetPreparsedData(handle,out var data)) return Miss(ProbeIssue.Descriptor);
        try
        {
            ushort count = 1;
            if (HidP_GetCaps(data,out var caps) != HidSuccess || caps.FeatureButtons != 0 || caps.FeatureValues != 1 ||
                caps.FeatureLength != 33 || caps.UsagePage != 0xff00 || caps.Usage != 1 ||
                HidP_GetValueCaps(FeatureReport,out var field,ref count,data) != HidSuccess ||
                count != 1 || !LingbaoField(field)) return Miss(ProbeIssue.Descriptor);
        }
        finally { HidD_FreePreparsedData(data); }
        byte[]? Read()
        {
            var buffer = new byte[33];
            buffer[0] = 15;
            if (!HidD_GetFeature(handle,buffer,buffer.Length)) { observation.Fail(ProbeIssue.ReadFailed); return null; }
            observation.Observe(buffer.Length,LingbaoIdentity(buffer) ? ProbeReply.Matched : ProbeReply.Rejected);
            return buffer;
        }
        var reading = LingbaoSample(target,Read,request => {
            bool sent = LingbaoRefresh(target,() => HidD_SetFeature(handle,request,request.Length),
                Stopwatch.GetTimestamp() / Math.Max(1L, Stopwatch.Frequency / 1000));
            if (!sent) observation.Fail(ProbeIssue.WriteFailed);
            return sent;
        },Thread.Sleep);
        if (reading.Age == ReadingAge.Historical) observation.Observe(33,ProbeReply.Cached);
        return reading;
    }

    [DllImport("hid.dll",ExactSpelling = true)]
    static extern int HidP_GetValueCaps(int type, out BatteryCaps caps, ref ushort count, nint data);
}
