using DenoBattery;
using System.Net;
using System.Text;
using System.Text.Json;

static class FeedbackChecks
{
    public static void Run(Action<bool,string> check)
    {
        var devices = new BatteryDevice[] {
            new(@"USB\VID_1532&PID_00B6\secret-serial", "Razer DeathAdder V3 Pro", DeviceKind.Mouse, null, Connection.Usb),
            new("bluetooth:1234-abcd", "Alice's keyboard", DeviceKind.Keyboard, 0),
            new("headset:FFEEDD001122", "Alice's headset", DeviceKind.Earbuds, 79),
            InputIdentity.BuiltIn
        };
        var report = FeedbackReport.Build(devices, [
            "249A:5C2F  0001:0002  8/0/0  无电量协议 / no battery profile",
            "249A:5C2F  0001:0002  8/0/0  无电量协议 / no battery profile Alice",
            "输入 / Input 1532:00B6  Mouse, Keyboard -> Mouse / Usb",
            "046D:C548  FF00:0002  20/20/0", "046D:C548  HidPlus  Mouse 90%, Keyboard 0%",
            "scan failed 0x80070002", "373B:124F  BitMouse  无有效读数 / no valid reply",
            @"C:\Users\Alice", "046D:C548  secret", "Alice", "FFEEDD001122", "someone@domain.com"
        ]);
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
        var payload = FeedbackReport.Create(1,"读数缺失",false,report);
        using var json = JsonDocument.Parse(payload.Serialize());
        check(json.RootElement.GetProperty("diagnostics").GetString() == "" &&
            json.RootElement.GetProperty("message").GetString() == "读数缺失" &&
            json.RootElement.GetProperty("category").GetString() == "missing",
            "取消附带诊断时请求中不含设备和系统数据");
        var full = FeedbackReport.Create(0, "中文引号 \"\r\n",true,report);
        using var withLog = JsonDocument.Parse(full.Serialize());
        check(withLog.RootElement.GetProperty("diagnostics").GetString() == report &&
              Encoding.UTF8.GetByteCount(report) < 24576, "诊断预览与发送内容一致");
        foreach (var (code,body,expected) in new[] { (201,"12","#12"),(201,"error","failed"),
            (200,"12","failed"),(429,"","limit"),(503,"","offline"),(502,"","failed") })
        {
            var handler = new Mock(code,body);
            using var client = new HttpClient(handler);
            check(full.Send(client).GetAwaiter().GetResult() == expected &&
                handler.Posts.SequenceEqual([FeedbackReport.Worker + "/v1/feedback"]),
                $"反馈回执 {code}，状态 {expected}，不重复提交");
        }
        foreach (var probe in new[] {"network", "timeout", "portal", "unavailable"})
        {
            var handler = new Mock(201,"31",probe);
            using var client = new HttpClient(handler);
            check(full.Send(client).GetAwaiter().GetResult() == "#31" &&
                handler.Posts.SequenceEqual([FeedbackReport.Gateway + "/v1/feedback"]),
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

    sealed class Mock(int status,string body,string probe = "ok") : HttpMessageHandler
    {
        public readonly List<string> Posts = [];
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
            if (status == 0) throw new HttpRequestException();
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) {Content=new StringContent(body)});
        }
    }
}
