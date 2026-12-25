namespace DenoBattery;

// Only the normal battery transaction can update these fields. No buffers,
// exception strings, event counts, device handles or timestamps are retained.
enum ProbeReply { None, Short, Rejected, LinkOnly, Echo, InvalidChecksum, EmptyLevel, OutOfRange, Matched, Cached, Notification }
enum ProbeIssue { None, Busy, Cooldown, Timeout, OpenFailed, Descriptor, WriteFailed, ReadFailed,
    AccessDenied, Cancelled, IoError, Unavailable, Ambiguous, Changed, NoValue, Waiting }

readonly record struct ProbeEvidence(ProbeReply Reply = ProbeReply.None, ushort Size = 0,
    ProbeIssue Issue = ProbeIssue.None)
{
    public static ProbeIssue Failure(Exception error) => error switch {
        TimeoutException => ProbeIssue.Timeout,
        OperationCanceledException => ProbeIssue.Cancelled,
        UnauthorizedAccessException => ProbeIssue.AccessDenied,
        IOException => ProbeIssue.IoError,
        _ => ProbeIssue.Unavailable
    };

    public string Summary => $"reply={Reply} bytes={Size} issue={Issue}";
}

// Owned by one poll. Report the strongest response seen during retries.
// A matched handshake by itself never implies a successful battery reading.
sealed class ProbeObservation
{
    public ProbeEvidence Evidence { get; private set; }

    public bool Match(byte[] buffer, Func<byte[],bool> accept, UsbTarget target)
    {
        bool matched = accept(buffer);
        Observe(buffer.Length,matched ? ProbeReply.Matched : Rejection(target,buffer));
        return matched;
    }

    // Only classify known status formats; never copy bytes from input reports.
    static ProbeReply Rejection(UsbTarget target,byte[] frame)
    {
        if (target.Code == "2B89:0043" && target.Profile.Protocol == BatteryProtocol.Hs6209 &&
            frame.Length == 8 && frame[0] == 0xb5)
        {
            if (frame[1] is 5 or 0x67) return ProbeReply.LinkOnly;
            if (frame[1] == 1 && frame[2] == 1)
                return frame[3] == 0 ? ProbeReply.EmptyLevel : ProbeReply.OutOfRange;
        }
        if (target.Code == "0C45:FEFE" && target.Profile.Protocol is BatteryProtocol.Sonix or BatteryProtocol.HfdKeyboard or BatteryProtocol.SonixRadio &&
            frame.Length == 33 && frame[0] == 0 && frame[1] == 0x20 && frame[2] == 1 && frame[3] == 0)
        {
            if ((frame.Take(32).Sum(b => (int)b) & 255) != frame[32]) return ProbeReply.InvalidChecksum;
            if (frame[4] > 100) return ProbeReply.OutOfRange;
            if (frame[4] == 0)
                return frame.Skip(5).Take(27).All(b => b == 0) ? ProbeReply.Echo : ProbeReply.EmptyLevel;
        }
        return ProbeReply.Rejected;
    }

    public void Observe(int length, ProbeReply reply)
    {
        if (length is > 0 and <= ushort.MaxValue && reply >= Evidence.Reply)
            Evidence = new(reply,(ushort)length);
    }

    public void Fail(ProbeIssue issue)
    {
        if (Evidence.Issue == ProbeIssue.None) Evidence = Evidence with { Issue = issue };
    }
}
