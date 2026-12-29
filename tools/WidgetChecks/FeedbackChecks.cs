using DenoBattery;
using System.Net;
using System.Text;
using System.Text.Json;

static class FeedbackChecks
{
    public static void Run(Action<bool,string> check)
    {
        VerificationChecks.Run(check);
        var devices = new BatteryDevice[] {
            new(@"USB\VID_1532&PID_00B6\secret-serial", "Razer DeathAdder V3 Pro", DeviceKind.Mouse, null, Connection.Usb),
            new("bluetooth:1234-abcd", "Alice's keyboard", DeviceKind.Keyboard, 0),
            new("headset:FFEEDD001122", "Alice's headset", DeviceKind.Earbuds, 79),
            InputIdentity.BuiltIn
        };
        string[] trace = [
            "249A:5C2F  0001:0002  8/0/0  无电量协议 / no battery profile",
            "249A:5C2F  0001:0002  8/0/0  无电量协议 / no battery profile Alice",
            "输入 / Input 1532:00B6  Mouse, Keyboard -> Mouse / Usb",
            "046D:C548  FF00:0002  20/20/0", "046D:C548  HidPlus  Mouse 90%, Keyboard 0%",
            "scan failed 0x80070002", "373B:124F  BitMouse  无有效读数 / no valid reply",
            @"C:\Users\Alice", "046D:C548  secret", "Alice", "FFEEDD001122", "someone@domain.com"
        ];
        int builds = 0;
        var draft = new FeedbackReport.Draft(() => { builds++; return (devices,trace); });
        var blank = new Mock(201,"123");
        using (var client = new HttpClient(blank))
            check(Enumerable.Range(0,FeedbackReport.Categories.Length).All(index =>
                draft.Create(index," \t\r\n\u200B\uFEFF").Send(client).GetAwaiter().GetResult()=="empty") &&
                blank.Posts.Count==0 && builds==0 && draft.Create(0,"键盘").HasDetails,
                "只有类别或不可见字符时本地拦截，不读取诊断，纯文字仍可发送");
        check(builds == 0 && draft.Preview == "" && draft.Create(1,"").Diagnostics == "" && builds == 0,
            "未勾选时打开、复制或生成请求均不读取诊断");
        draft.Include(true);
        var missingCode = LaunchDiagnostics.ErrorCode(LaunchStage.Graphics,
            new FileNotFoundException(@"private directory", "libSkiaSharp.dll"));
        var arbitrary = LaunchDiagnostics.ErrorCode(LaunchStage.Graphics,
            new FileNotFoundException("private message", @"C:\private\libSkiaSharp.dll"));
        check(missingCode.Length<=64 && FeedbackReport.RecentError(missingCode)=="Graphics 0x80070002 Native SameBuild" &&
            FeedbackReport.RecentError(missingCode[..^32] + new string('0',32))=="Graphics 0x80070002 Native OtherBuild" &&
            FeedbackReport.RecentError("Graphics 0x80070002")=="Graphics 0x80070002" &&
            FeedbackReport.RecentError(arbitrary)=="Graphics 0x80070002 Other SameBuild" &&
            !arbitrary.Contains("private") && FeedbackReport.RecentError(missingCode+"\n") == null &&
            FeedbackReport.RecentError(missingCode.Replace("Native","private")) == null,
            "图形缺件摘要只含固定类别及是否同一构建，忽略路径、原文及非法后缀");
        var report = draft.Preview;
        check(draft.Create(1,"").HasDetails,"只勾选诊断仍可提交，说明无需重复填写");
        check(report.Contains("panel Mouse 1532:00B6") && report.Contains("Razer DeathAdder V3 Pro") &&
            report.Contains("Mouse, Keyboard -> Mouse") && report.Contains("20/20/0") && report.Contains("0x80070002") &&
            report.Contains("HidPlus  Mouse 90%, Keyboard 0%") && report.Contains("no valid reply") &&
            report.Contains("no battery profile") && report.Contains("lower-priority Keyboard"),
            "诊断包含面板选择、复合接口、错误码及电量查询结果");
        check(!new[] {"secret","Alice","FFEEDD001122","1234-abcd","someone@"}.Any(report.Contains),
            "不发送自定义设备名、设备实例、蓝牙地址、文件路径及非白名单日志");
        var receiver = FeedbackReport.Build([
            new(@"HID\VID_1532&PID_00C1&MI_00\secret", "Alice", DeviceKind.Mouse, 90, Connection.Receiver)
        ], ["1532:00C1  0001:0002  9/0/91", "1532:00C1  Razer  Mouse 90%"]);
        check(receiver.Contains("panel Mouse 1532:00C1 Receiver Current 90 model=Razer Viper V3 Pro") &&
            receiver.Contains("9/0/91") && receiver.Contains("Razer  Mouse 90%") &&
            !receiver.Contains("Alice") && !receiver.Contains("secret"),
            "雷蛇反馈仅包含已知型号、接口摘要和查询结果");
        trace = ["scan pending"];
        var full = draft.Create(0, "中文引号 \"\r\n");
        check(builds == 1 && draft.Create(0,"").Diagnostics == report && !report.Contains("scan pending"),
            "空说明也能附带诊断，托盘刷新不会替换已经预览的内容");
        draft.Include(false);
        var payload = draft.Create(1,"读数缺失");
        using var json = JsonDocument.Parse(payload.Serialize());
        check(json.RootElement.GetProperty("diagnostics").GetString() == "" &&
            json.RootElement.GetProperty("message").GetString() == "读数缺失" &&
            json.RootElement.GetProperty("category").GetString() == "missing",
            "取消附带诊断时请求中不含设备和系统数据");
        check(!draft.Create(1,"").HasDetails && draft.Preview == "" && builds == 1 && !Encoding.UTF8.GetString(payload.Serialize()).Contains("1532"),
            "撤回后清空预览，复制与发送不保留诊断");
        draft.Include(true);
        check(builds == 2 && draft.Preview.Contains("scan pending") && !draft.Preview.Contains("HidPlus") &&
            new FeedbackReport.Draft(() => (devices,trace)).Create(0,"").Diagnostics == "",
            "重新同意使用最近扫描，关闭后新反馈不复用授权");
        bool fail = false;
        var interrupted = new FeedbackReport.Draft(() => fail ? throw new IOException("sensitive") : (devices,trace));
        interrupted.Include(true);
        fail = true;
        try { interrupted.Include(true); } catch (IOException) { }
        check(interrupted.Create(0,"").Diagnostics == "", "预览生成失败时不会发送旧摘要或异常内容");
        using var withLog = JsonDocument.Parse(full.Serialize());
        check(withLog.RootElement.GetProperty("diagnostics").GetString() == report &&
              Encoding.UTF8.GetByteCount(report) < 24576, "诊断预览与发送内容一致");
        var denied = new Mock(201,"1");
        using (var client = new HttpClient(denied))
            check(payload.Send(client).GetAwaiter().GetResult() == "#1" && denied.Diagnostics == "",
                "仅文字发送的模拟 HTTP 请求没有诊断内容");
        CheckEvidence(check);
        foreach (var (code,body,expected) in new[] { (201,"12","#12"),(201,"error","failed"),
            (200,"12","failed"),(429,"","limit"),(503,"","offline"),(502,"","failed") })
        {
            var handler = new Mock(code,body);
            using var client = new HttpClient(handler);
            check(full.Send(client).GetAwaiter().GetResult() == expected &&
                handler.Diagnostics == report && handler.Posts.SequenceEqual([FeedbackReport.Worker + "/v1/feedback"]),
                $"反馈回执 {code}，状态 {expected}，不重复提交");
        }
        foreach (var probe in new[] {"network", "timeout", "portal", "unavailable"})
        {
            var handler = new Mock(201,"31",probe);
            using var client = new HttpClient(handler);
            check(full.Send(client).GetAwaiter().GetResult() == "#31" &&
                handler.Diagnostics == report && handler.Posts.SequenceEqual([FeedbackReport.Gateway + "/v1/feedback"]),
                $"直连检查失败时通过 Pages 单次提交，模拟 {probe}");
        }
        var lost = new Mock(0,"");
        using var offline = new HttpClient(lost);
        try
        {
            full.Send(offline).GetAwaiter().GetResult();
            throw new InvalidOperationException("Expected lost response");
        }
        catch (HttpRequestException)
        {
            check(lost.Posts.Count == 1, "提交后丢失回执不再经另一入口重发");
        }
    }

    static void CheckEvidence(Action<bool,string> check)
    {
        var observation = new ProbeObservation();
        observation.Observe(4,ProbeReply.Short);
        observation.Observe(33,ProbeReply.Rejected);
        observation.Fail(ProbeIssue.Timeout);
        var rejected = observation.Evidence;
        observation.Observe(33,ProbeReply.Matched);
        check(rejected == new ProbeEvidence(ProbeReply.Rejected,33,ProbeIssue.Timeout) &&
            observation.Evidence == new ProbeEvidence(ProbeReply.Matched,33),
            "迟到的电量应答不会修改之前取出的超时摘要，重试成功可清除失败状态");
        string prefix = "0C45:FEFE  Sonix  无有效读数 / no valid reply  ";
        string hardware = @"\\?\hid#vid_0c45&pid_fefe";
        var mi = DeviceReader.InterfaceTag(hardware + "&mi_03&col01#Alice&mi_77#secret");
        check(mi == "  MI_03" && DeviceReader.InterfaceTag(hardware+"#serial&mi_78#") == "" &&
            DeviceReader.InterfaceTag(hardware+"&mi_abcdef#serial") == "",
            "接口编号只取硬件段内两个十六进制位，不读取设备实例中的相似字段");
        string accepted = prefix + rejected.Summary;
        string port = "0C45:FEFE  FF60:0061  33/33/0" + mi;
        var safe = FeedbackReport.Build([], [port,accepted,accepted+" secret",accepted+"\r\nAlice",
            prefix+"reply=00AABBCC bytes=33 issue=None", prefix+"reply=Matched bytes=33 issue=Alice",
            port + " raw=FFEEDD", "0C45:FEFE  Sonix  Keyboard 101%"]);
        check(safe.Contains(port) && safe.Contains(accepted) && safe.Split("reply=").Length == 2 &&
            !new[]{"Alice","secret","00AABBCC","FFEEDD","101%"}.Any(safe.Contains),
            "协议摘要只接受固定状态和长度，拒绝报文、换行、额外字段及越界电量");
        var crowded = new DeviceReader.ScanTrace();
        for (int i = 0; i < 130; i++) crowded.Add("249A:5C2F  0001:0002  65/65/65  MI_01  无电量协议 / no battery profile");
        crowded.Add(accepted);
        const string functionLevel = "1A2C:7FFF  WindowsUsbFunction  Keyboard 42%";
        crowded.Add(functionLevel);
        string clipped = FeedbackReport.Build([],crowded.Snapshot());
        check(clipped.Contains(functionLevel),"密集接口下保留 USB 功能节点电量来源，不包含设备实例信息");
        string linkOnly = "2B89:0043  Hs6209  无有效读数 / no valid reply  reply=LinkOnly bytes=8 issue=Timeout";
        var flags = FeedbackReport.Build([], [linkOnly,linkOnly+" raw=secret",prefix+"reply=Echo bytes=33 issue=NoValue"]);
        check(flags.Contains(linkOnly) && flags.Contains("reply=Echo") && !flags.Contains("secret") &&
            flags.Split("LinkOnly").Length==2,"链路与回显诊断只接受枚举摘要，附加原始字段的整行丢弃");
        check(clipped.Length <= 6000 && clipped.Contains(accepted) && clipped.EndsWith("profile\r\n[truncated]"),
            "大量接口不能挤掉协议结果，超长预览按完整行截断");
    }

    sealed class Mock(int status,string body,string probe = "ok") : HttpMessageHandler
    {
        public readonly List<string> Posts = [];
        public string? Diagnostics;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method == HttpMethod.Get)
            {
                if (request.RequestUri?.AbsoluteUri != FeedbackReport.Worker + "/health" ||
                    request.Content != null || Posts.Count != 0) throw new InvalidOperationException();
                if (probe == "network") throw new HttpRequestException();
                if (probe == "timeout") throw new TaskCanceledException();
                return Task.FromResult(new HttpResponseMessage(probe == "unavailable" ?
                    HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK) {
                    Content = new StringContent(probe == "portal" ? "<html>" : "Deno Feedback v1")
                });
            }
            if (request.RequestUri?.Scheme != "https" || request.Method != HttpMethod.Post ||
                request.Content?.Headers.ContentType?.MediaType != "application/json") throw new InvalidOperationException();
            Posts.Add(request.RequestUri.AbsoluteUri);
            using var json = JsonDocument.Parse(request.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult());
            Diagnostics = json.RootElement.GetProperty("diagnostics").GetString();
            if (status == 0) throw new HttpRequestException();
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) {Content=new StringContent(body)});
        }
    }
}
