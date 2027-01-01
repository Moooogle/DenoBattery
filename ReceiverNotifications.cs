namespace DenoBattery;

// Windows queues input reports only while the collection is open. IN9
// heartbeats can be 30 s apart, and some keyboards send only on a change.
sealed class ReceiverNotifications(BatteryProtocol protocol, string? code = null)
{
    private int? latest;
    private long received;
    private bool pending;
    private ushort size;
    private byte semicoPage;
    internal ProbeIssue Failure { get; private set; }

    internal void End(ProbeIssue issue)
    {
        // Never carry a pending value over a failed or disconnected handle.
        pending = false;
        latest=null;
        Failure = issue == ProbeIssue.None ? ProbeIssue.ReadFailed : issue;
    }

    internal bool Observe(byte[] frame, long now)
    {
        int level;
        if (protocol==BatteryProtocol.Semico && code=="1A2C:8FFF")
        {
            if (!SemicoStatus(frame)) return false;
            var next=SemicoLive(frame) ? (int?)frame[6] : null;
            bool refresh=latest!=next || next.HasValue && (semicoPage!=frame[5] || now-received>=15_000);
            latest=next;
            semicoPage=frame[5];
            pending=next.HasValue;
            received=now;
            size=65;
            return refresh;
        }
        if (protocol == BatteryProtocol.InphicSle)
        {
            if (frame.Length != 64 || !frame.AsSpan().StartsWith(new byte[]{6,0xfa,3,0,0,3}) ||
                frame[7] > 1) return false;
            level = frame[6];
        }
        else if (protocol == BatteryProtocol.ByPush)
        {
            if (frame.Length != 20 || !frame.AsSpan().StartsWith(new byte[]{19,10,1,0,4,5}) ||
                (frame[7] & 0xee) != 0 || (frame.Take(19).Sum(b => (int)b) & 255) != frame[19]) return false;
            level = frame[6];
            // A cable transition can send a fixed 50 even when nearly full.
            if (level == 50 && (!latest.HasValue || Math.Abs(latest.Value - level) > 5)) return false;
        }
        else if (protocol == BatteryProtocol.Rapoo && code == "24AE:1462" && UsbQueries.Vt3Status(frame))
            level = frame[8];
        else return false;
        if (level is 0 or > 100) return false;
        bool changed = latest != level || now - received >= 90_000;
        latest = level;
        received = now;
        pending = true;
        size = (ushort)frame.Length;
        return changed;
    }

    internal static bool SemicoStatus(byte[] b) => b.Length==65 &&
        b[0]==0 && b[1]==0xaa && b[2]==0x55 && b[3]==0xcc && b[4]==0x33 && b[5] is 0x0e or 0xfd;
    internal static bool SemicoLive(byte[] b) => SemicoStatus(b) && b[6] is >=1 and <=100 &&
        b[7]==1 && b[8]<=1;

    internal BatteryDevice Reading(UsbTarget target,long now,out ProbeEvidence evidence)
    {
        if (protocol!=BatteryProtocol.Semico) return target.Reading(Take(now,out evidence));
        var fresh=pending;
        pending=false;
        if (latest==null || now-received is <0 or >=15_000)
        {
            evidence=new(Issue:Failure==ProbeIssue.None ? ProbeIssue.Waiting : Failure);
            return target.Reading(null);
        }
        // FD is used by both ML7 mice and GKM100 keyboards. Never infer a
        // mouse from this page, or turn a repeated tray refresh into a sample.
        evidence=new(fresh ? ProbeReply.Notification : ProbeReply.Cached,size);
        return target.Reading(latest) with {
            Kind=semicoPage==0x0e ? DeviceKind.Keyboard : DeviceKind.SharedReceiver,
            Age=fresh ? ReadingAge.Current : ReadingAge.Recent
        };
    }

    // Re-reading the same notification must not reset the history timer.
    internal int? Take(long now) => Take(now,out _);

    internal int? Take(long now,out ProbeEvidence evidence)
    {
        bool fresh = pending && now - received is >= 0 and < 90_000;
        pending = false;
        evidence = fresh ? new(ProbeReply.Notification,size) :
            new(Issue:Failure == ProbeIssue.None ? ProbeIssue.Waiting : Failure);
        return fresh ? latest : null;
    }
}

static partial class DeviceReader
{
    sealed class Watch(UsbTarget target)
    {
        internal readonly ReceiverNotifications Samples = new(target.Profile.Protocol,target.Code);
        internal readonly CancellationTokenSource Stop = new();
    }

    static readonly Dictionary<string,Watch> Watches = new(StringComparer.OrdinalIgnoreCase);
    internal static Action? NotificationReady;

    internal static void RetainNotifications(IEnumerable<UsbTarget> targets)
    {
        var paths = new HashSet<string>(targets.Where(t => t.UseNotifications(NotificationReady != null))
            .Select(t => t.Port.Path),StringComparer.OrdinalIgnoreCase);
        lock (Watches)
        {
            foreach (var path in Watches.Keys.Where(p => !paths.Contains(p)).ToArray())
            {
                var old = Watches[path];
                Watches.Remove(path);
                if (old.Samples.Failure == ProbeIssue.None) old.Stop.Cancel();
            }
        }
    }

    static BatteryDevice NotificationReading(UsbTarget target,out ProbeEvidence evidence)
    {
        var path = target.Port.Path;
        lock (Watches)
        {
            if (Watches.TryGetValue(path,out var watch) && watch.Samples.Failure == ProbeIssue.None)
                return watch.Samples.Reading(target,DesktopRuntime.Milliseconds,out evidence);
            // Report the previous failure once and retry on the normal scan.
            evidence = new(Issue:watch?.Samples.Failure ?? ProbeIssue.Waiting);
            Watches[path] = watch = new(target);
            _ = Task.Run(() => Listen(target,watch));
            return target.Reading(null);
        }
    }

    static async Task Listen(UsbTarget target, Watch watch)
    {
        string path = target.Port.Path;
        var observation = new ProbeObservation();
        try
        {
            var token = watch.Stop.Token;
            token.ThrowIfCancellationRequested();
            using var channel = new HidChannel(target,observation);
            await channel.Listen(frame =>
            {
                bool changed;
                lock (Watches)
                {
                    if (!Watches.TryGetValue(path,out var current) || current != watch) return;
                    changed = watch.Samples.Observe(frame,DesktopRuntime.Milliseconds);
                }
                if (changed) NotificationReady?.Invoke();
            },token);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException) { observation.Fail(ProbeEvidence.Failure(e)); }
        finally
        {
            lock (Watches)
            {
                if (Watches.TryGetValue(path,out var current) && current == watch)
                    watch.Samples.End(observation.Evidence.Issue);
                watch.Stop.Dispose();
            }
        }
    }
}
