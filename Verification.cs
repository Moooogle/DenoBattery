using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DenoBattery;

// Target names and physical IDs are local UI state only. The request has a separate wire type.
internal sealed record CheckTarget(string Target, string LocalId, string Label)
{
    public override string ToString() => Label;
    internal static CheckTarget[] Options(int category, BatteryDevice[] snapshot, UiText ui)
    {
        if (category == 3) return [new("App","","Deno")];
        if (category is < 0 or > 2) return [];
        List<CheckTarget> choices = [];
        foreach (var kind in new[]{DeviceKind.Keyboard,DeviceKind.Mouse,DeviceKind.Earbuds,DeviceKind.Gamepad})
        {
            var generic = ui.DeviceName(new("","",kind,null));
            var matches = snapshot.Where(d=>d.Kind==kind && d.Id.Length!=0 &&
                d.Connection!=Connection.BuiltIn && d.Age==ReadingAge.Current).ToArray();
            foreach (var d in matches)
            {
                string label = ui.DeviceName(d);
                choices.Add(new(kind.ToString(),kind==DeviceKind.Gamepad ? "" : d.Id,
                    label==generic ? generic : generic+" · "+label));
            }
            if (matches.Length==0 || category==0)
                choices.Add(new(kind.ToString(),"",generic+(ui.English ? " · Not listed" : " · 未列出")));
        }
        return choices.ToArray();
    }
}

[DataContract]
internal sealed class CheckRequest
{
    [DataMember(Name="version")] internal string Version = UpdateFeed.Current.ToString();
    [DataMember(Name="target")] internal string Target = "";
}

[DataContract]
internal sealed class CheckResult
{
    [DataMember(Name="issue")] internal long Issue;
    [DataMember(Name="ticket")] internal string Ticket = "";
    [DataMember(Name="version")] internal string Version = "";
    [DataMember(Name="outcome")] internal string Outcome = "";
    [DataMember(Name="reconnected")] internal bool Reconnected;

    internal async Task<bool> Send(HttpClient client, CancellationToken token)
    {
        string host = await FeedbackReport.SelectHost(client,token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        using var content = new ByteArrayContent(CheckJob.Encode(this));
        content.Headers.ContentType = new("application/json");
        using var response = await client.PostAsync(host+"/v1/feedback",content,token).ConfigureAwait(false);
        // The server deduplicates a lost receipt by the single result on the original issue.
        return (int)response.StatusCode is 400 or 409 or 410 ||
            (int)response.StatusCode==200 && await response.Content.ReadAsStringAsync().ConfigureAwait(false)=="recorded";
    }
}

[DataContract]
internal sealed class CheckJob
{
    [DataMember] internal long Issue;
    [DataMember] internal string Ticket = "";
    [DataMember] internal string Original = "";
    [DataMember] internal string Target = "";
    [DataMember] internal string Binding = "";
    [DataMember] internal long Expires;
    [DataMember] internal CheckResult? Result;
    // Transient counters only. Do not persist readings, traces or device IDs.
    private long? last;
    private int seconds, hits, samples, absent, hidden, band, present, tail;
    private int? first, previous;
    private bool changed, jumped, lost, recovered, candidate;
    internal static bool TicketValid(string? s) => s!=null && Regex.IsMatch(s,@"\A[0-9a-f]{64}\z");

    internal static byte[] Encode<T>(T value)
    {
        using var stream = new MemoryStream();
        new DataContractJsonSerializer(typeof(T)).WriteObject(stream,value);
        return stream.ToArray();
    }
    internal static CheckJob Create(long issue,string ticket,CheckTarget choice,Version original,DateTime now)
    {
        if (!TicketValid(ticket) || issue<=0) throw new ArgumentException();
        var j = new CheckJob {Issue=issue,Ticket=ticket,Original=original.ToString(3),
            Target=choice.Target,Expires=now.AddDays(30).Ticks};
        if (choice.LocalId.Length>0 && choice.Target!="Gamepad") j.Binding=j.LocalKey(choice.LocalId);
        return j;
    }
    string LocalKey(string id)
    {
        using var hmac = new HMACSHA256(Encoding.ASCII.GetBytes(Ticket));
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(id.ToUpperInvariant())));
    }
    internal bool Active(Version version,DateTime now) => Result==null && now.Ticks<Expires &&
        Version.TryParse(Original,out var before) && version>before;

    internal void Finish(Version version,string outcome)
    {
        Result ??= new() {Issue=Issue,Ticket=Ticket,Version=version.ToString(3),Outcome=outcome,
            Reconnected=recovered && outcome is "changed" or "reading" or "intermittent"};
    }

    // Only successful, unmerged scans count. Short retries, sleeping through a
    // period, ambiguous matches and an unrelated panel selection cannot pass.
    internal void Observe(Version version,DateTime utc,long ms,BatteryDevice[] raw,BatteryDevice[] panel)
    {
        if (Target=="App" || !Active(version,utc)) return;
        bool adjacent=false;
        if (last is long t)
        {
            long delta=ms-t;
            if (delta<25_000) return;
            adjacent=delta<=75_000;
            if (adjacent) seconds+=(int)(delta/1000);
            else { tail=0; absent=0; }
        }
        last=ms;
        var matches=raw.Where(d=>d.Id.Length!=0 && d.Kind.ToString()==Target &&
            d.Connection!=Connection.BuiltIn && (Binding=="" || LocalKey(d.Id)==Binding)).ToArray();
        // A rate-limited scan has no new evidence, even if the panel still shows history.
        if (matches.Length==1 && matches[0].PollSkipped) { previous=null; return; }
        samples++;
        bool fresh=false;
        if (matches.Length==1)
        {
            var d=matches[0];
            var row=panel.FirstOrDefault(p=>p.Id.Equals(d.Id,StringComparison.OrdinalIgnoreCase) && p.Kind==d.Kind);
            if (d.Age==ReadingAge.Current)
            {
                present++;
                if (row is {Age:ReadingAge.Current}) candidate=true;
                if (row==null) hidden++;
                else if (d.Estimated || d.Band.HasValue) band++;
                else if (d.Percent is >=0 and <=100 && row.Age==ReadingAge.Current &&
                    !row.Estimated && row.Percent==d.Percent)
                {
                    fresh=true;
                    hits++;
                    first ??= d.Percent;
                    changed |= first!=d.Percent;
                    // Flag large discontinuities for review without diagnosing
                    // a faulty battery or inferring a charging state.
                    if (adjacent && tail>0 && previous.HasValue && Math.Abs(previous.Value-d.Percent.Value)>=30)
                        jumped=true;
                    previous=d.Percent;
                    recovered |= lost;
                    tail++;
                }
            }
            absent=0;
        }
        else if (matches.Length==0 && present>0 && ++absent>=2) lost=true;
        if (!fresh) tail=0;
        if (seconds<600 || samples<10) return;
        string outcome = Binding=="" ? (candidate ? "candidate" : "unconfirmed") :
            present<3 ? "unconfirmed" : jumped ? "jump" : hits>0 ?
                (tail>=3 && hits*5>=samples*4 ? (changed ? "changed" : "reading") : "intermittent") :
            hidden==present ? "hidden" : band>0 ? "band" : "noLevel";
        Finish(version,outcome);
    }
}

// The independent timer must itself be punctual. Ignore suspended, modal and
// delayed ticks. Only an actual acknowledgement gives credit for responsiveness.
internal sealed class UiHeartbeat
{
    long? previous;
    int missed, seconds;
    internal string? Step(long now,bool paused,bool acknowledged)
    {
        long gap=now-(previous??now);
        previous=now;
        if (paused || gap is <8_000 or >15_000) { missed=0; return null; }
        if (!acknowledged) return ++missed>=6 ? "stall" : null;
        missed=0;
        seconds+=Math.Min(10,(int)(gap/1000));
        return seconds>=1800 ? "responsive" : null;
    }
}
