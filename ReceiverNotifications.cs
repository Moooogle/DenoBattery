namespace DenoBattery;

// Windows queues input reports only while the collection is open. IN9
// heartbeats can be 30 s apart, and some keyboards send only on a change.
sealed class ReceiverNotifications(BatteryProtocol protocol, string? code = null)
{
    private int? latest;
    private long received;
    private bool pending;
    private ushort size;
    internal ProbeIssue Failure { get; private set; }

    internal void End(ProbeIssue issue)
    {
        // Never carry a pending value over a failed or disconnected handle.
        pending = false;
        Failure = issue == ProbeIssue.None ? ProbeIssue.ReadFailed : issue;
    }

    internal bool Observe(byte[] frame, long now)
    {
        int level;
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

    static int? NotificationLevel(UsbTarget target,out ProbeEvidence evidence)
    {
        var path = target.Port.Path;
        lock (Watches)
        {
            if (Watches.TryGetValue(path,out var watch) && watch.Samples.Failure == ProbeIssue.None)
                return watch.Samples.Take(DesktopRuntime.Milliseconds,out evidence);
            // Report the previous failure once and retry on the normal scan.
            evidence = new(Issue:watch?.Samples.Failure ?? ProbeIssue.Waiting);
            Watches[path] = watch = new(target);
            _ = Task.Run(() => Listen(target,watch));
            return null;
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
