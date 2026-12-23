namespace DenoBattery;

// Windows queues input reports only while the collection is open. IN9
// heartbeats can be 30 s apart, and some keyboards send only on a change.
sealed class ReceiverNotifications(BatteryProtocol protocol)
{
    private int? latest;
    private long received;
    private bool pending;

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
        else return false;
        if (level is 0 or > 100) return false;
        bool changed = latest != level || now - received >= 90_000;
        latest = level;
        received = now;
        pending = true;
        return changed;
    }

    // Re-reading the same notification must not reset the history timer.
    internal int? Take(long now)
    {
        if (!pending) return null;
        pending = false;
        return now - received is >= 0 and < 90_000 ? latest : null;
    }
}

static partial class DeviceReader
{
    sealed class Watch(UsbTarget target)
    {
        internal readonly ReceiverNotifications Samples = new(target.Profile.Protocol);
        internal readonly CancellationTokenSource Stop = new();
    }

    static readonly Dictionary<string,Watch> Watches = new(StringComparer.OrdinalIgnoreCase);
    internal static Action? NotificationReady;

    internal static void RetainNotifications(IEnumerable<UsbTarget> targets)
    {
        var paths = new HashSet<string>(targets.Where(t => t.Profile.Protocol is
            BatteryProtocol.InphicSle or BatteryProtocol.ByPush).Select(t => t.Port.Path),StringComparer.OrdinalIgnoreCase);
        lock (Watches)
        {
            foreach (var path in Watches.Keys.Where(p => !paths.Contains(p)).ToArray())
            {
                var old = Watches[path];
                Watches.Remove(path);
                old.Stop.Cancel();
            }
        }
    }

    static int? NotificationLevel(UsbTarget target)
    {
        var path = target.Port.Path;
        lock (Watches)
        {
            if (!Watches.TryGetValue(path,out var watch))
            {
                Watches[path] = watch = new(target);
                _ = Task.Run(() => Listen(target,watch));
            }
            return watch.Samples.Take(DesktopRuntime.Milliseconds);
        }
    }

    static async Task Listen(UsbTarget target, Watch watch)
    {
        string path = target.Port.Path;
        try
        {
            var token = watch.Stop.Token;
            token.ThrowIfCancellationRequested();
            using var channel = new HidChannel(target);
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
            or ArgumentException or InvalidOperationException) { }
        finally
        {
            lock (Watches)
            {
                if (Watches.TryGetValue(path,out var current) && current == watch) Watches.Remove(path);
                watch.Stop.Dispose();
            }
        }
    }
}
