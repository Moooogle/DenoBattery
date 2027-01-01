using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace DenoBattery;

static partial class DeviceReader
{
    // Synchronous Windows HID feature calls cannot always be cancelled. Never
    // stack another poll on a blocked handle or wait indefinitely for a driver.
    static readonly HashSet<string> Busy = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string,long> SlowPolls = new(StringComparer.OrdinalIgnoreCase);
    static bool DeferCooldown(UsbTarget target) => target.Profile.Protocol is
        BatteryProtocol.Lingbao or BatteryProtocol.HfdKeyboard or BatteryProtocol.DragonflyStatus or BatteryProtocol.GlwKeyboard
        or BatteryProtocol.SonixRadio or BatteryProtocol.MchoseA7Pro;

    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint Size, Tick; }
    [DllImport("user32.dll")]
    static extern bool GetLastInputInfo(ref LastInput input);
    internal static bool RecentlyActive(uint now,uint tick) => unchecked(now-tick)<30_000;
    static bool UserActive()
    {
        var input=new LastInput { Size=8 };
        return GetLastInputInfo(ref input) && RecentlyActive(unchecked((uint)DesktopRuntime.Milliseconds),input.Tick);
    }

    internal static void RecordRequest(UsbTarget target, long now)
    {
        if (DeferCooldown(target))
            lock (SlowPolls) SlowPolls[target.Port.Path] = now;
    }
    internal static bool CanPoll(UsbTarget target, long now)
    {
        // Repeating a BlackShark wake-up can interrupt audio. Count failed attempts too.
        int interval = UsbProfiles.IsSlowAudio(target.Code) ? 300_000 :
            target.Profile.Protocol == BatteryProtocol.GlwKeyboard && target.Port.Interface(2) ? 600_000 :
            target.Profile.Protocol is BatteryProtocol.Lingbao or BatteryProtocol.MchoseA7Pro ? 60_000 :
            target.Code is "3554:FA09" or "2B89:0043" || target.Profile.Protocol is BatteryProtocol.Mk71 or BatteryProtocol.AulaWired
                or BatteryProtocol.HfdKeyboard or BatteryProtocol.Hs6219 or BatteryProtocol.DragonflyStatus or BatteryProtocol.GlwKeyboard ||
            target.Profile.Protocol == BatteryProtocol.SonixRadio || target.StandardInput ? 25_000 :
            target.Profile.Protocol == BatteryProtocol.Evision && !target.Profile.Cable ? 600_000 : 0;
        if (interval == 0) return true;
        // Standard snapshots and vendor status reads can share a collection.
        // Rate-limit them independently, while Busy still locks the real path.
        string key = target.Profile.Protocol == BatteryProtocol.StandardHid
            ? "standard:" + target.Port.Path : target.Port.Path;
        lock (SlowPolls)
        {
            if (SlowPolls.TryGetValue(key, out long last) && now - last < interval) return false;
            // Busy reserves the path during I/O. Failed opens must not
            // consume the retry window on receivers that can be waking up.
            if (!DeferCooldown(target)) SlowPolls[key] = now;
            return true;
        }
    }

    static HidChannel? OpenShort(UsbTarget target, ProbeObservation observation)
    {
        if (target.ShortPort == null) return null;
        try { return new HidChannel(target with { Port = target.ShortPort, ShortPort = null }, observation); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
    internal readonly record struct PollResult(BatteryDevice[] Values, bool Deferred = false, ProbeEvidence Evidence = default);

    static async Task<PollResult> PollBounded(UsbTarget target)
    {
        // One-shot VT3 diagnostics still need a bounded wait for the first report.
        if (target.UseNotifications(NotificationReady != null))
        {
            var reading = NotificationReading(target,out var evidence);
            return new([reading], Evidence: evidence);
        }
        bool shared = target.Profile.Protocol == BatteryProtocol.HidPlus;
        BatteryDevice[] missed = shared || target.Profile.Protocol is BatteryProtocol.StandardHid or BatteryProtocol.Bragi
            or BatteryProtocol.LeobogGm3 or BatteryProtocol.RogOmni or BatteryProtocol.Mk71 or BatteryProtocol.AulaWired
            ? [] : [target.Reading(null)];
        string path = target.Port.Path;
        if (target.Profile.Protocol==BatteryProtocol.GlwKeyboard && target.Port.Interface(2) &&
            NotificationReady!=null && !UserActive()) return new(missed,true,new(Issue:ProbeIssue.Cooldown));
        lock (Busy)
        {
            if (Busy.Contains(path)) return new(missed,true,new(Issue:ProbeIssue.Busy));
            if (!CanPoll(target, Stopwatch.GetTimestamp() /
                Math.Max(1L, Stopwatch.Frequency / 1000))) return new(missed,true,new(Issue:ProbeIssue.Cooldown));
            Busy.Add(path);
        }
        var observation = new ProbeObservation();
        var work = Task.Run(async () =>
        {
            try
            {
                if (target.Profile.Protocol == BatteryProtocol.StandardHid) return ReadStandard(target,observation);
                if (target.Profile.Protocol == BatteryProtocol.Lingbao) return [ReadLingbao(target,observation)];
                if (target is OmniTarget omni) return await UsbQueries.ReadOmni(omni,
                    (t,q,accept) => SendOmni(t,q,accept,observation));
                using var channel = new HidChannel(target,observation);
                if (target.Profile.Protocol == BatteryProtocol.LeobogGm3) await Task.Delay(180);
                if (shared)
                {
                    using var other = OpenShort(target,observation);
                    return await HidPlus.Read(target, channel.Send, other == null ? null : other.Send);
                }
                return await UsbQueries.ReadWireless(target, channel.Send, channel.Write);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or
                OperationCanceledException or ArgumentException or InvalidOperationException)
            {
                observation.Fail(ProbeEvidence.Failure(e));
                return missed;
            }
            finally { lock (Busy) Busy.Remove(path); }
        });
        int deadline = target.Passive ? 6000 : shared || target is OmniTarget ||
            target.Profile.Protocol == BatteryProtocol.Hs6209 ? 4200 :
            target.Code == "3554:FA09" ? 3100 :
            target.Profile.Protocol is BatteryProtocol.DragonflyStatus or BatteryProtocol.GlwKeyboard ? 2400 :
            target.Profile.Protocol is BatteryProtocol.Evision or BatteryProtocol.Centurion or BatteryProtocol.Bragi ? 2800 : 1800;
        var done = await Task.WhenAny(work, Task.Delay(deadline));
        // A synchronous driver may still be running. Never reference its mutable
        // observation after the deadline or carry it into the next scan.
        if (done != work) return new(missed,true,new(Issue:ProbeIssue.Timeout));
        var values = await work;
        if (!values.Any(d => d.HasReading && d.Age == ReadingAge.Current)) observation.Fail(ProbeIssue.NoValue);
        return new(values,Evidence:observation.Evidence);
    }

    // A busy OMNI keyboard collection must not suppress a working mouse, or vice versa.
    static async Task<byte[]?> SendOmni(UsbTarget target, byte[] request, Func<byte[], bool> accept, ProbeObservation observation)
    {
        try
        {
            using var channel = new HidChannel(target,observation);
            return await channel.Send(request, accept, 1000);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            observation.Fail(ProbeEvidence.Failure(e));
            return null;
        }
    }

    internal static bool ByteReport(BatteryCaps field, byte reportId, int size) =>
        field.Report == reportId && field.Bits == 8 && field.Count == size - 1 && field.Range == 0 && field.Alias == 0;

    [DllImport("hid.dll",EntryPoint="HidP_GetValueCaps",ExactSpelling=true)]
    static extern unsafe int GetReportFields(int type, BatteryCaps* fields, ref ushort count, nint data);

    internal static bool UniqueByteReport(BatteryCaps[] fields, byte report, int size)
    {
        // Some fixed-usage arrays are returned as one value by Windows.
        // With exactly one report ID and no buttons, the verified maximum
        // is the length of that report. Never infer it across different IDs.
        if (fields.Length == 1 && fields[0].Count == 1 && (size == 64 || report == 19 && size == 20))
            return ByteReport(fields[0],report,2);
        return fields.Count(f => f.Report == report) == 1 && fields.Any(f => ByteReport(f,report,size));
    }

    static unsafe bool HasReport(nint data, int type, ushort count, byte report, int bytes)
    {
        if (count is 0 or > 64) return false;
        var fields = new BatteryCaps[count];
        fixed (BatteryCaps* buffer = fields)
            return GetReportFields(type,buffer,ref count,data) == HidSuccess && count == fields.Length &&
                UniqueByteReport(fields,report,bytes);
    }

    // HIDP_CAPS reports the maximum length only. Verify the actual report
    // ID and byte count in each direction before using vendor commands.
    static bool VerifiedReports(SafeFileHandle handle, UsbTarget target)
    {
        var port = target.Port;
        if (target.Profile.Protocol==BatteryProtocol.Semico)
            return target.Code=="1A2C:8FFF" && port.Interface(0) && port.Is(0xff02,2) && target.Passive &&
                TryCaps(handle,out var live) && live.UsagePage==0xff02 && live.Usage==2 &&
                live.InputLength==65 && live.OutputLength==65 && live.FeatureLength==0;
        if (target.Code == "24AE:1462" && target.Profile.Protocol == BatteryProtocol.Rapoo)
            return TryCaps(handle,out var current) && port.Is(current.UsagePage,current.Usage) &&
                current.InputLength == port.Input && current.OutputLength == port.Output && current.FeatureLength == 0;
        bool dragonfly = target.Profile.Protocol == BatteryProtocol.DragonflyStatus;
        bool glw = target.Profile.Protocol == BatteryProtocol.GlwKeyboard;
        bool a7 = target.Profile.Protocol == BatteryProtocol.MchoseA7Pro;
        if ((a7 || glw && port.Interface(2)) &&
            !ProductName(handle).Trim().Equals(port.Product.Trim(),StringComparison.OrdinalIgnoreCase)) return false;
        bool radio = target.Profile.Protocol == BatteryProtocol.SonixRadio;
        if (target.Profile.Model == "Langtu T87" &&
            !ProductName(handle).Equals("Langtu T87-2.4G",StringComparison.OrdinalIgnoreCase)) return false;
        if (radio && (!port.SonixRadio || SonixRevision(handle) != port.RadioRevision ||
            ProductName(handle) != port.Product)) return false;
        byte report = target.Profile.Protocol switch
        {
            BatteryProtocol.InphicSle => 6, BatteryProtocol.BetopKp70C => 2, BatteryProtocol.ByPush => 19,
            _ => 0
        };
        if (report == 0 && !dragonfly && !glw && !a7 && !radio && !(target.Profile.Protocol == BatteryProtocol.HfdKeyboard &&
            (target.Profile.Model is "AJAZZ AK820MAX" or "GS3101T-PRO" or "Langtu T87" || port.Output == 65))) return true;
        if (!HidD_GetPreparsedData(handle,out var data)) return false;
        try
        {
            bool Report(int type)
            {
                ushort count = 1;
                return HidP_GetValueCaps(type,out var field,ref count,data) == HidSuccess &&
                    count == 1 && (dragonfly ? DragonflyField(field,port.Output) :
                        glw ? GlwField(field) : ByteReport(field,0,port.Output));
            }
            if (HidP_GetCaps(data,out var caps) != HidSuccess || caps.UsagePage != port.Page || caps.Usage != port.Usage ||
                caps.InputLength != port.Input || caps.OutputLength != port.Output || caps.FeatureLength != (a7 ? 65 : 0)) return false;
            if (a7) return UsbProfiles.A7Control(port) && caps.FeatureButtons==0 &&
                HasReport(data,FeatureReport,caps.FeatureValues,0x11,21);
            if (report != 0)
                return caps.InputButtons == 0 && HasReport(data,InputReport,caps.InputValues,report,port.Input) &&
                    (target.Passive || caps.OutputButtons == 0 && HasReport(data,1,caps.OutputValues,report,port.Output));
            return caps.InputButtons == 0 && caps.InputValues == 1 && caps.OutputButtons == 0 && caps.OutputValues == 1 &&
                Report(InputReport) && Report(1);
        }
        finally { HidD_FreePreparsedData(data); }
    }

    sealed class HidChannel : IDisposable
    {
        readonly UsbTarget target;
        readonly SafeFileHandle? feature;
        readonly FileStream? stream;
        readonly int input;
        readonly ProbeObservation? observation;

        public HidChannel(UsbTarget device, ProbeObservation? observation = null)
        {
            this.observation = observation;
            target = device;
            var port = device.Listener ?? device.Port;
            input = port.Input;
            try
            {
                if (device.Feature)
                {
                    // Windows owns the Razer mouse input stream. Request no stream
                    // access and exchange only HID feature reports on this handle.
                    uint access = device.Profile.Protocol is BatteryProtocol.Razer or BatteryProtocol.BlackSharkX
                        or BatteryProtocol.WlMouse or BatteryProtocol.Avnera or BatteryProtocol.Stinger
                        or BatteryProtocol.Sprime or BatteryProtocol.Ninjutso or BatteryProtocol.Delux
                        or BatteryProtocol.Dareu or BatteryProtocol.Nano8K or BatteryProtocol.LeobogGm3
                        or BatteryProtocol.MchoseG87 or BatteryProtocol.XcFeature or BatteryProtocol.AulaWired or BatteryProtocol.MchoseA7Pro
                        ? 0u : 0xc0000000u;
                    feature = CreateFileW(device.Port.Path, access, 3, 0, 3, 0, 0);
                    if (feature.IsInvalid) { observation?.Fail(ProbeIssue.OpenFailed); throw new IOException(); }
                    if (device.Profile.Protocol==BatteryProtocol.MchoseA7Pro && !VerifiedReports(feature,device))
                    { observation?.Fail(ProbeIssue.Descriptor); throw new IOException(); }
                    if (device.Listener == null) return;
                }
                bool listen = device.Passive || device.Listener != null;
                var handle = CreateFileW(port.Path, listen ? 0x80000000u : 0xc0000000u, 3, 0, 3, 0x40000000, 0);
                try
                {
                    if (handle.IsInvalid) { observation?.Fail(ProbeIssue.OpenFailed); throw new IOException(); }
                    if (!VerifiedReports(handle,device)) { observation?.Fail(ProbeIssue.Descriptor); throw new IOException(); }
                    stream = new FileStream(handle, listen ? FileAccess.Read : FileAccess.ReadWrite, 1, true);
                }
                catch { handle.Dispose(); throw; }
            }
            catch { Dispose(); throw; }
        }

        public async Task Listen(Action<byte[]> observe, CancellationToken token)
        {
            if (!target.Passive || stream == null || stream.CanWrite) throw new InvalidOperationException();
            var buffer = new byte[input];
            while (!token.IsCancellationRequested)
            {
                int length = await stream.ReadAsync(buffer,0,input,token);
                if (length == 0) break;
                if (length == input) observe(buffer);
            }
        }

        public async Task<bool> Write(byte[] request)
        {
            if (stream == null || target.Passive || target.Feature || request.Length != target.Port.Output) return false;
            using var timeout = new CancellationTokenSource(300);
            await stream.WriteAsync(request, 0, request.Length, timeout.Token);
            return true;
        }

        public async Task<byte[]?> Send(byte[]? request, Func<byte[], bool> accept, int milliseconds)
        {
            if (feature != null)
            {
                if (target.Profile.Protocol==BatteryProtocol.MchoseA7Pro && request!=null)
                    RecordRequest(target,Stopwatch.GetTimestamp()/Math.Max(1L,Stopwatch.Frequency/1000));
                if (target.Profile.Protocol == BatteryProtocol.AulaWired) await Task.Delay(15);
                if (request == null || !HidD_SetFeature(feature, request, request.Length))
                {
                    observation?.Fail(ProbeIssue.WriteFailed);
                    return null;
                }
                if (stream == null)
                {
                    var timer = Stopwatch.StartNew();
                    int attempts=target.Profile.Protocol==BatteryProtocol.MchoseA7Pro ? 2 : 12;
                    for (int attempt = 0; attempt < attempts && timer.ElapsedMilliseconds < milliseconds; attempt++)
                    {
                        int delay = target.Profile.Protocol switch
                        {
                            BatteryProtocol.Razer or BatteryProtocol.BlackSharkX => 65,
                            BatteryProtocol.WlMouse or BatteryProtocol.Avnera => 100,
                            BatteryProtocol.Stinger => 50,
                            BatteryProtocol.MchoseG87 => 25,
                            BatteryProtocol.MchoseA7Pro => 90,
                            BatteryProtocol.AulaWired => 30,
                            BatteryProtocol.XcFeature => 20,
                            BatteryProtocol.LeobogGm3 => 30,
                            BatteryProtocol.Eweadn => 200,
                            BatteryProtocol.Sprime or BatteryProtocol.Ninjutso or BatteryProtocol.Delux
                                or BatteryProtocol.Dareu => 30,
                            _ => 12
                        };
                        await Task.Delay(attempt == 0 ? delay : 12);
                        byte[] response = new byte[request.Length];
                        response[0] = request[0];
                        if (!HidD_GetFeature(feature, response, response.Length)) observation?.Fail(ProbeIssue.ReadFailed);
                        else if (Match(response,accept)) return response;
                    }
                    return null;
                }
            }
            if (stream == null) return null;
            if (target.Profile.Protocol == BatteryProtocol.Hs6209 && request != null)
            {
                // Some Inphic receivers silently ignore WriteFile. Use the same status
                // request over the HID control pipe with a read already pending.
                try
                {
                    var answer = await Transfer(request, accept, milliseconds);
                    if (answer != null) return answer;
                }
                catch (IOException) { }
                using var limit = new CancellationTokenSource(2500);
                var pending = Receive(accept, limit.Token);
                bool sent = false;
                try { sent = HidD_SetOutputReport(stream.SafeFileHandle, request, request.Length); }
                finally { if (!sent) { observation?.Fail(ProbeIssue.WriteFailed); limit.Cancel(); } }
                var result = await pending;
                return sent ? result : null;
            }
            return await Transfer(request, accept, milliseconds);
        }

        async Task<byte[]?> Transfer(byte[]? request, Func<byte[], bool> accept, int milliseconds)
        {
            using var timeout = new CancellationTokenSource(milliseconds);
            try
            {
                if (request != null && !target.Feature)
                {
                    await stream!.WriteAsync(request, 0, request.Length, timeout.Token);
                    RecordRequest(target,Stopwatch.GetTimestamp() / Math.Max(1L,Stopwatch.Frequency / 1000));
                }
                return await Receive(accept, timeout.Token);
            }
            // Receive handles its own deadline. A timed-out write must not
            // look like a successful F87 wake query with a silent reply.
            catch (OperationCanceledException) when (timeout.IsCancellationRequested &&
                target.Profile.Model != "AULA F87ProV2") { observation?.Fail(ProbeIssue.Timeout); return null; }
        }

        bool Match(byte[] buffer, Func<byte[],bool> accept) => observation?.Match(buffer,accept,target) ?? accept(buffer);

        async Task<byte[]?> Receive(Func<byte[], bool> accept, CancellationToken token)
        {
            try
            {
                var buffer = new byte[input];
                while (!token.IsCancellationRequested)
                {
                    int length = await stream!.ReadAsync(buffer, 0, buffer.Length, token);
                    if (length == 0) break;
                    if (length != input) observation?.Observe(length,ProbeReply.Short);
                    else if (Match(buffer,accept)) return buffer;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            if (token.IsCancellationRequested) observation?.Fail(ProbeIssue.Timeout);
            return null;
        }

        public void Dispose()
        {
            stream?.Dispose();
            feature?.Dispose();
        }
    }

    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] buffer, int size);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_SetOutputReport(SafeFileHandle handle, byte[] buffer, int size);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] buffer, int size);
}
