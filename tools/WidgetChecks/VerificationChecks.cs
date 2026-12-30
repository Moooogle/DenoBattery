using DenoBattery;
using System.Net;
using System.Text;
using System.Text.Json;

static class VerificationChecks
{
    const string Secret="0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    static readonly Version old=new(1,2,9), newer=new(1,2,10);
    static readonly DateTime now=DateTime.UtcNow;
    static readonly BatteryDevice keyboard=new("usb:secret-unit","Private keyboard",DeviceKind.Keyboard,0,Connection.Receiver);
    static readonly CheckTarget target=new("Keyboard",keyboard.Id,keyboard.Name);
    static CheckJob Job(CheckTarget? choice=null) => CheckJob.Create(123,Secret,choice??target,old,now);
    static void Sample(CheckJob job,int i,BatteryDevice[] raw,BatteryDevice[]? panel=null) =>
        job.Observe(newer,now.AddSeconds(i*30),i*30_000,raw,panel??WidgetState.From(raw,[]).Rows);
    static CheckResult Measure(Func<int,BatteryDevice[]> get,CheckTarget? t=null,BatteryDevice[]? panel=null)
    {
        var j=Job(t);
        for(int i=0;i<=20;i++) Sample(j,i,get(i),panel);
        return j.Result!;
    }
    public static void Run(Action<bool,string> check)
    {
        var ui=UiText.For(Language.Chinese);
        BatteryDevice[] seen=[keyboard,InputIdentity.BuiltIn];
        var draft=new FeedbackReport.Draft(()=>(seen,[]));
        var normal=draft.Create(1,"test");
        check(!Encoding.UTF8.GetString(normal.Serialize()).Contains("verification") &&
            CheckTarget.Options(4,seen,ui).Length==0 && draft.Targets(3,ui) is [{Target:"App"}],
            "默认无验证请求，建议类不跟踪，异常类只允许程序目标");
        draft.Include(true);
        seen=[keyboard with {Id="new-unit"}];
        check(draft.Targets(1,ui).Count(x=>x.Target=="Keyboard")==1 &&
            draft.Targets(1,ui).Any(t=>t.LocalId==keyboard.Id),
            "诊断快照与验证设备一致，内置键盘不参与，后续扫描不会偷换目标");
        draft.Include(false);
        var report=draft.Create(1,"test");
        report.Verification=new() {Target="Keyboard"};
        string text=Encoding.UTF8.GetString(report.Serialize());
        check(report.Diagnostics=="" && text.Contains("verification") && !text.Contains("secret-unit") &&
            !text.Contains("Private keyboard") && !text.Contains("new-unit"),
            "仅授权更新验证不附加诊断、设备名称或实例路径");
        var http=new Mock();
        using var client=new HttpClient(http);
        check(report.Send(client).GetAwaiter().GetResult()=="#123" && report.Ticket==Secret &&
            normal.Send(client).GetAwaiter().GetResult()=="#123" && normal.Ticket==null,
            "回传凭据只接受自愿提交的有效回执");
        var j=Job();
        check(!j.Active(old,now) && !j.Active(new(1,2,8),now) && !j.Active(newer,now.AddDays(30)) &&
            j.Active(newer,now) && Job() is {Result:null},"不验证旧版、回退、同版和过期授权");
        for(int i=0;i<20;i++) Sample(j,i,[keyboard]);
        check(j.Result==null,"不足十分钟不报稳定读数");
        Sample(j,20,[keyboard]);
        check(j.Result is {Outcome:"reading",Reconnected:false} &&
            Measure(i=>[keyboard with {Percent=i}]).Outcome=="changed",
            "真实零值和变化可区分，变化不作准确性证明");
        check(Measure(i=>[keyboard with {Percent=i==0 ? 10 : 90}]).Outcome=="jump",
            "短时间大幅跳变单独标记，不能视为读数正常");
        var payload=Encoding.UTF8.GetString(CheckJob.Encode(j.Result));
        using var wire=JsonDocument.Parse(payload);
        check(wire.RootElement.EnumerateObject().Select(x=>x.Name).Order().SequenceEqual(
            new[]{"issue","outcome","reconnected","ticket","version"}) && !payload.Contains(j.Binding) &&
            !payload.Contains(keyboard.Name) && !payload.Contains(keyboard.Id) &&
            j.Result!.Send(client,CancellationToken.None).GetAwaiter().GetResult() && http.LastBody==payload,
            "验证请求严格限五个字段，不回传本机摘要、数值、型号、原始报文或时间");
        check(Measure(i=>[keyboard with {Age=ReadingAge.Historical}]).Outcome=="unconfirmed" &&
            Measure(i=>[keyboard with {Age=ReadingAge.Recent}]).Outcome=="unconfirmed" &&
            Measure(i=>[keyboard with {Id="other"}]).Outcome=="unconfirmed" &&
            Measure(i=>[InputIdentity.BuiltIn]).Outcome=="unconfirmed" &&
            Measure(i=>[keyboard,keyboard]).Outcome=="unconfirmed","缓存、内置键盘、其他设备或重复设备不能当作原设备");
        check(Measure(i=>[keyboard with {Percent=null,ShowReceiver=true}],panel:[keyboard with {Age=ReadingAge.Historical}]).Outcome=="noLevel" &&
            Measure(i=>[keyboard],panel:[keyboard with {Id="other"}]).Outcome=="hidden" &&
            Measure(i=>[keyboard with {Estimated=true}]).Outcome=="band",
            "仅接收器、面板未入选、估算值分别回传，排除面板历史值");
        check(Measure(i=>i is 5 or 6 ? [] : [keyboard]) is {Outcome:"reading",Reconnected:true} &&
            Measure(i=>i==20 ? [] : [keyboard]) is {Outcome:"intermittent",Reconnected:false} &&
            Measure(i=>[keyboard],target with {LocalId=""}).Outcome=="candidate",
            "重连后重新读到值才报恢复，最后掉线和不明同类不能报稳定");
        check(Measure(i=>[new("xinput:1","",DeviceKind.Gamepad,78)],new("Gamepad","xinput:1","")).Outcome=="candidate",
            "手柄槽位复用不证明同一实体");
        var shortScan=Job();
        var limited=Job();
        for (int i=0;i<=20;i++)
            Sample(limited,i,[i%10==0 ? keyboard : keyboard with {Percent=null,PollSkipped=true}]);
        check(limited.Result==null,"限频跳过的轮次不能凑成十次采样");
        for (int i=21;i<=27;i++) Sample(limited,i,[keyboard]);
        check(limited.Result?.Outcome=="reading","限频轮次不计为间歇读数");
        for(int i=0;i<100;i++) shortScan.Observe(newer,now,i*1000,[keyboard],[keyboard]);
        shortScan.Observe(newer,now,800_000,[keyboard],[keyboard]);
        check(shortScan.Result==null,"密集重试和休眠间隔不计作长期验证");
        var beat=new UiHeartbeat();
        beat.Step(0,false,false);
        check(Enumerable.Range(1,5).All(n=>beat.Step(n*10_000,false,false)==null) &&
            beat.Step(200_000,false,false)==null && beat.Step(210_000,true,false)==null &&
            Enumerable.Range(1,5).All(n=>beat.Step(210_000+n*10_000,false,false)==null) &&
            beat.Step(270_000,false,false)=="stall","六次独立心跳失联才报告疑似无响应，休眠或菜单重置计数");
        var responsive=new UiHeartbeat();
        check(Enumerable.Range(0,180).All(i=>responsive.Step(i*10000,false,true)==null) &&
            responsive.Step(1800000,false,true)=="responsive","程序正常结果需要累计半小时真实窗口回执");
        QueueTests(check);
    }
    static void QueueTests(Action<bool,string> check)
    {
        string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        var store=new CheckStore(dir,b=>b,b=>b);
        try
        {
            var before=new VerificationQueue(store,old);
            check(!before.Enroll(1,null,target) && !Directory.Exists(dir) &&
                before.Enroll(1,Secret,target,now) && !before.Enroll(1,Secret,target,now) &&
                before.Enroll(2,Secret,new("App","",""),now) && before.Enroll(3,Secret,target,now) && before.Cancel(3),
                "无有效回执不落盘，授权按单隔离，撤销后移除");
            string raw=File.ReadAllText(Path.Combine(dir,"1.check"));
            check(!raw.Contains(keyboard.Name) && !raw.Contains(keyboard.Id),"加密前本地状态也不含名称或设备原文");
            before.AppEvent("crash",now);
            var after=new VerificationQueue(store,newer);
            after.Restore(now);
            check(after.Numbers.SequenceEqual(new long[]{1,2}) && store.Load(now).All(j=>j.Result==null),
                "重启只恢复已同意的反馈，原版异常不算新版复现");
            after.AppEvent("crash",now);
            for(int i=0;i<=20;i++) after.Scan([keyboard],[keyboard],i*30_000,now.AddSeconds(30*i));
            var recovered=new VerificationQueue(store,newer);
            recovered.Restore(now);
            var posts=new List<string>();
            Task<bool> Record(CheckResult result,CancellationToken ct)
            {posts.Add(result.Outcome); return Task.FromResult(true);}
            recovered.Deliver(now,Record).GetAwaiter().GetResult();
            recovered.Deliver(now.AddMinutes(1),Record).GetAwaiter().GetResult();
            recovered.Deliver(now.AddMinutes(2),Record).GetAwaiter().GetResult();
            check(posts.Order().SequenceEqual(new[]{"crash","reading"}) && !store.Load(now).Any(),
                "跨重启恢复新版本异常与设备验证，每条回执成功后不重发");
            store.Save(Job());
            var retry=new VerificationQueue(store,newer);
            retry.Restore(now);
            for(int i=0;i<=20;i++) retry.Scan([keyboard],[keyboard],i*30_000,now);
            retry.Deliver(now,(_,_)=>Task.FromResult(false)).GetAwaiter().GetResult();
            retry.Deliver(now.AddMinutes(1),Record).GetAwaiter().GetResult();
            check(retry.Numbers.Length==1 && retry.Cancel(123),"回传失败退避期间可撤销");
            retry.Deliver(now.AddHours(1),Record).GetAwaiter().GetResult();
            store.Save(Job());
            check(posts.Count==2 && !store.Load(now.AddDays(31)).Any() && !Directory.GetFiles(dir).Any(),
                "撤销后不再发送，过期授权本地清除");
        }
        finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
    }

    sealed class Mock : HttpMessageHandler
    {
        public string LastBody="";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if(request.Method==HttpMethod.Get) return new(HttpStatusCode.OK){Content=new StringContent("Deno Feedback v1")};
            LastBody=await request.Content!.ReadAsStringAsync(ct);
            if(LastBody.Contains("ticket")) return new(HttpStatusCode.OK){Content=new StringContent("recorded")};
            var ack=new HttpResponseMessage(HttpStatusCode.Created){Content=new StringContent("123")};
            ack.Headers.Add("X-Deno-Check",Secret);
            return ack;
        }
    }
}
