using System.Net.Http;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace DenoBattery;

// Per-user, per-report consent. The updater replaces program files only.
// The test harness supplies an isolated store and transport.
internal sealed class CheckStore(string directory,Func<byte[],byte[]> protect,Func<byte[],byte[]> unprotect)
{
    string FileName(long id) => Path.Combine(directory,id.ToString(System.Globalization.CultureInfo.InvariantCulture)+".check");
    internal void Save(CheckJob job)
    {
        var bytes=protect(CheckJob.Encode(job));
        Directory.CreateDirectory(directory);
        string file=FileName(job.Issue), temp=file+".tmp";
        try
        {
            File.WriteAllBytes(temp,bytes);
            if (File.Exists(file)) File.Replace(temp,file,null);
            else File.Move(temp,file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    internal void Delete(long issue) => File.Delete(FileName(issue));
    internal IEnumerable<CheckJob> Load(DateTime now)
    {
        if (!Directory.Exists(directory)) yield break;
        foreach (string path in Directory.GetFiles(directory,"*.check"))
        {
            CheckJob? job=null;
            try
            {
                if (new FileInfo(path).Length<=8192)
                {
                    using var stream=new MemoryStream(unprotect(File.ReadAllBytes(path)));
                    job=(CheckJob?)new DataContractJsonSerializer(typeof(CheckJob)).ReadObject(stream);
                }
                if (job==null || job.Issue<=0 || FileName(job.Issue)!=path || !CheckJob.TicketValid(job.Ticket) ||
                    job.Expires<=now.Ticks || job.Expires>now.AddDays(30).Ticks ||
                    !Version.TryParse(job.Original,out var original) ||
                    job.Target is not ("App" or "Mouse" or "Keyboard" or "Earbuds" or "Gamepad") ||
                    job.Result is { } r && (r.Issue!=job.Issue || r.Ticket!=job.Ticket ||
                        !Version.TryParse(r.Version,out var measured) || measured<=original))
                {
                    File.Delete(path);
                    continue;
                }
            }
            catch (Exception) { continue; }
            yield return job;
        }
    }
}

internal sealed class VerificationQueue(CheckStore store,Version version)
{
    internal static VerificationQueue? Current { get; private set; }
    internal static void Start()
    {
#if NETFRAMEWORK
        try
        {
            var root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (root.Length==0) return;
            var storage=new CheckStore(Path.Combine(root,"DenoBattery","Checks"),
                data=>ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser),
                data=>ProtectedData.Unprotect(data,null,DataProtectionScope.CurrentUser));
            var queue=new VerificationQueue(storage,UpdateFeed.Current);
            queue.Restore(DateTime.UtcNow);
            Current=queue;
        }
        catch (Exception) { } // Optional feedback must never block startup.
#endif
    }

    readonly object gate=new();
    readonly Dictionary<long,CheckJob> jobs=[];
    System.Threading.Timer? timer;
    CancellationTokenSource? sending;
    long sendingId;
    DateTime nextSend;
    readonly Dictionary<long,DateTime> retryAfter=new();
    readonly UiHeartbeat heartbeat=new();
    Func<bool>? ping;
    internal long[] Numbers { get { lock(gate) return jobs.Keys.OrderBy(i=>i).ToArray(); } }
    internal void Restore(DateTime now)
    {
        foreach (var job in store.Load(now)) jobs[job.Issue]=job;
    }
    internal bool Enroll(long id,string? ticket,CheckTarget target,DateTime? submitted=null)
    {
        if (ticket==null) return false;
        lock(gate)
        {
            try
            {
                if (jobs.ContainsKey(id)) return false;
                var job=CheckJob.Create(id,ticket,target,version,submitted??DateTime.UtcNow);
                store.Save(job);
                jobs[id]=job;
                return true;
            }
            catch (Exception) { return false; }
        }
    }
    internal bool Cancel(long id)
    {
        lock(gate)
        {
            if (sendingId==id) sending?.Cancel();
            try { store.Delete(id); jobs.Remove(id); retryAfter.Remove(id); return true; }
            catch (Exception) { return false; }
        }
    }
    internal void Scan(BatteryDevice[] raw,BatteryDevice[] rows,long ms,DateTime utc)
    {
        lock(gate)
        {
            foreach (var job in jobs.Values)
            {
                if (!job.Active(version,utc) || job.Target=="App") continue;
                try
                {
                    job.Observe(version,utc,ms,raw,rows);
                    if (job.Result!=null) store.Save(job);
                }
                catch (Exception) { }
            }
        }
    }
    internal void AppEvent(string outcome,DateTime utc)
    {
        lock(gate)
        {
            foreach (var job in jobs.Values.Where(j=>j.Target=="App" && j.Active(version,utc)))
            {
                job.Finish(version,outcome);
                try { store.Save(job); } catch (Exception) { }
            }
        }
    }
    internal void Run(Func<bool> post)
    {
        lock(gate)
        {
            if (!jobs.Values.Any(j=>version>new Version(j.Original))) return;
            // When there is no opt-in for this build there is no heartbeat,
            // service check, network request or recurring verification timer.
            ping=post;
            timer=new System.Threading.Timer(_=>Tick(),null,10_000,10_000);
        }
    }
    int ack, pause, ticking;
    internal void Ack() => Interlocked.Exchange(ref ack,1);
    internal void Pause() => Interlocked.Exchange(ref pause,1);
    internal void Stop()
    {
        lock(gate)
        {
            timer?.Dispose();
            timer=null;
            sending?.Cancel();
            ping=null;
        }
    }
    void Tick()
    {
        if (Interlocked.Exchange(ref ticking,1)!=0) return;
        try
        {
            lock(gate)
            {
                if (ping==null) return;
                var utc=DateTime.UtcNow;
                foreach (var id in jobs.Values.Where(j=>j.Expires<=utc.Ticks).Select(j=>j.Issue).ToArray()) Cancel(id);
                if (jobs.Values.Any(j=>j.Target=="App" && j.Active(version,utc)))
                {
                    bool answered=Interlocked.Exchange(ref ack,0)!=0;
                    bool skip=Interlocked.Exchange(ref pause,0)!=0 || !ping();
                    if (heartbeat.Step(DesktopRuntime.Milliseconds,skip,answered) is string result) AppEvent(result,utc);
                }
                if (jobs.Values.Any(j=>j.Result!=null && version>=new Version(j.Result.Version))) _=Deliver(utc,Post);
                else if (!jobs.Values.Any(j=>j.Active(version,utc))) Stop();
            }
        }
        catch (Exception) { }
        finally { Interlocked.Exchange(ref ticking,0); }
    }
    static async Task<bool> Post(CheckResult result,CancellationToken cancellation)
    {
        using var client=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false}) {
            Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=1024
        };
        return await result.Send(client,cancellation).ConfigureAwait(false);
    }

    internal async Task Deliver(DateTime now,Func<CheckResult,CancellationToken,Task<bool>> send)
    {
        CheckJob? job;
        CancellationTokenSource cancel;
        lock(gate)
        {
            if (sending!=null || now<nextSend) return;
            job=jobs.Values.FirstOrDefault(j=>j.Result!=null && j.Expires>now.Ticks &&
                (!retryAfter.TryGetValue(j.Issue,out var retry) || now>=retry) &&
                version>=new Version(j.Result.Version));
            if (job==null) return;
            sending=cancel=new();
            sendingId=job.Issue;
            nextSend=now.AddSeconds(30);
        }
        bool done=false;
        try { done=await send(job.Result!,cancel.Token).ConfigureAwait(false); }
        catch (Exception) { }
        finally
        {
            lock(gate)
            {
                sending=null;
                sendingId=0;
                if (done) Cancel(job.Issue);
                else if (!cancel.IsCancellationRequested) retryAfter[job.Issue]=now.AddMinutes(15);
                cancel.Dispose();
            }
        }
    }
}
