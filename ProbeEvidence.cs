namespace DenoBattery;

// Only the normal battery transaction can update these fields. No buffers,
// exception strings, event counts, device handles or timestamps are retained.
enum ProbeReply { None, Short, Rejected, Matched, Cached, Notification }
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

    public bool Match(byte[] buffer, Func<byte[],bool> accept)
    {
        bool matched = accept(buffer);
        Observe(buffer.Length,matched ? ProbeReply.Matched : ProbeReply.Rejected);
        return matched;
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
