using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace DenoBattery;

[DataContract]
sealed class FeedbackReport
{
    internal const string Worker = "https://deno-feedback.moogle-design.workers.dev";
    internal const string Gateway = "https://deno-feedback-gateway.pages.dev";
    internal static readonly string[] Categories = ["identity", "missing", "level", "crash", "other"];
    [DataMember(Name = "category")] public string Category { get; private set; } = "";
    [DataMember(Name = "message")] public string Message { get; private set; } = "";
    [DataMember(Name = "diagnostics")] public string Diagnostics { get; private set; } = "";
    [DataMember(Name = "verification",EmitDefaultValue=false)] internal CheckRequest? Verification;
    internal string? Ticket { get; private set; }
    internal bool HasDetails => Message.Any(c => !char.IsWhiteSpace(c) && !char.IsControl(c) &&
        char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format) || Diagnostics.Length != 0;

    // One draft per dialog. Both clipboard and POST use the exact reviewed snapshot,
    // even if the tray completes another regular scan while the dialog is open.
    internal sealed class Draft(Func<(BatteryDevice[] Devices, string[] Trace)> latest)
    {
        public string Preview { get; private set; } = "";
        private BatteryDevice[]? frozen;
        internal CheckTarget[] Targets(int category,UiText ui) =>
            CheckTarget.Options(category,category==3 ? [] : frozen ?? latest().Devices,ui);
        public void Include(bool consent)
        {
            Preview = "";
            frozen = null;
            if (!consent) return;
            var (devices, trace) = latest();
            Preview = Build(devices, trace);
            frozen = devices.ToArray();
        }

        public FeedbackReport Create(int category, string message) =>
            new() { Category = Categories[category], Message = message.Trim(), Diagnostics = Preview };
    }

    // A new diagnostic field must be explicitly approved here before it leaves the device.
    const string Code = "[A-F0-9]{4}:[A-F0-9]{4}";
    const string Function = "(?:Mouse|Keyboard|Other)";
    const string Reading = @"(?:Mouse|Keyboard|Earbuds|Gamepad|SharedReceiver) (?:100|[1-9]?[0-9])%";
    static readonly string Evidence = "  reply=(?:" + string.Join("|",Enum.GetNames(typeof(ProbeReply))) +
        ") bytes=[0-9]{1,5} issue=(?:" + string.Join("|",Enum.GetNames(typeof(ProbeIssue))) + ")";
    static readonly Regex TracePattern = new(
        @"\A(?:scan pending|scan failed 0x[A-F0-9]{8}|" +
        "输入 / Input (?:" + Code + "|ACPI)  " + Function + "(?:, " + Function + "){0,2} -> " +
        "(?:(?:Mouse|Keyboard) / (?:Wired|Usb|BuiltIn|Dongle)|另查协议 / protocol|跳过 / skipped)|" +
        Code + "  (?:" + Code + "  [0-9]{1,5}/[0-9]{1,5}/[0-9]{1,5}(?:  MI_[A-F0-9]{2})?(?:  无电量协议 / no battery profile)?|无法读取接口信息 / unavailable|" +
        "接口不匹配或不唯一 / skipped|(?:G2Ble|WindowsBattery|WindowsHid|WindowsUsbFunction|" + string.Join("|", Enum.GetNames(typeof(BatteryProtocol))) +
        ")  (?:读取中 / pending|无有效读数 / no valid reply|" + Reading + "(?:, " + Reading + "){0,5})(?:" + Evidence + @")?))\z");

    private static string WindowsVersion()
    {
#if NETFRAMEWORK
        // Without an OS manifest Environment.OSVersion may report a compatibility version.
        try
        {
            var build = Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", null);
            if (build is string number && Regex.IsMatch(number, @"\A[0-9]{4,6}\z")) return "build " + number;
        }
        catch (Exception) { }
#endif
        return Environment.OSVersion.Version.ToString();
    }

    // Only return constants. USB product strings can contain personal names.
    static string? VerifiedModel(string? code, string name) => (code, name.ToUpperInvariant()) switch
    {
        ("248D:5B5F", "AULA SC580SE") => "AULA SC580SE",
        ("248D:5B5F", "AULA SC580") => "AULA SC580",
        ("2E3C:C365", "WIN 60 HE") => "WIN 60 HE",
        ("A8A5:2255", "EWEADN E7 PRO") => "EWEADN E7 PRO",
        ("A8A5:2255", "EWEADN E7") => "EWEADN E7",
        ("291D:385D", _) => UsbProfiles.MchoseHeadset(name),
        ("320F:5088", "ATK V75K" or "V75K") => "ATK V75K",
        ("320F:5088", "RAINY 75") => "Rainy 75",
        ("2717:50A9" or "2717:50A8", "XIAOMI MK71 PRO") => "Xiaomi MK71 Pro",
        ("32C2:0018", "ACER OKR232") => "Acer OKR232",
        ("391D:1A37", "VGN DRAGONFLY F1 V2 PRO+") => "VGN Dragonfly F1 V2 Pro+",
        ("0E6A:0110", "AULA G7") => "AULA G7",
        ("24AE:1462", "RAPOO VT3 V2") => "Rapoo VT3 V2",
        ("1A2C:7FFF", "AULA S100") => "AULA S100",
        ("1EA7:0066", "AIGO N18MAX") => "aigo N18max",
        ("1A2C:7FFF", "AULA S98") => "AULA S98",
        ("0C45:FEFE", "AULA F87PROV2") => "AULA F87ProV2",
        ("0C45:FEFE", "AULA MINI 60 HE PRO") => "AULA MINI 60 HE PRO",
        ("0C45:FEFE", "MINI 68 HE PRO") => "MINI 68 HE PRO",
        ("0C45:FEFE", "SMART875") => "SMART875",
        ("0C45:FEFE", "YUNZII B98 PRO") => "YUNZII B98 PRO",
        ("0C45:FEFE", "ERA75") => "ERA75",
        ("0C45:FEFE", "LANGTU T87") => "Langtu T87",
        ("0C45:FEFE", "GS3101T-PRO") => "GS3101T-PRO",
        ("0C45:FEFE", "XINMENG M75") => "XINMENG M75",
        ("3837:3033", "MCHOSE G87 V2") => "MCHOSE G87 V2",
        ("3837:3033", "MCHOSE K99 V3") => "MCHOSE K99 V3",
        ("5253:1021", "MCHOSE A7 PRO") => "MCHOSE A7 Pro",
        ("0C45:FEFE", "AJAZZ AK980 PRO") => "AJAZZ AK980 PRO",
        ("0C45:FEFE", "AJAZZ AK820MAX") => "AJAZZ AK820MAX",
        ("7768:642C", "INPHIC") => "Inphic",
        ("3554:FA09", "ILOVBEE B98") => "iLovbee B98",
        ("1915:1025" or "B6A4:4001" or "3554:FA09" or "258A:010C", "AULA F99") => "AULA F99",
        ("B6A4:4001", "LB-M8") => "LB-M8",
        ("3554:FB35" or "3554:FB36", "AULA V3 PRO") => "AULA V3 Pro",
        ("258A:010C", "AULA F99 PRO") => "AULA F99 Pro",
        ("1395:0303" or "1395:0101", "EPOS H3PRO HYBRID") => "EPOS H3PRO Hybrid",
        ("35BB:A209" or "35BB:A009", "HECATE G2") => "HECATE G2",
        _ => null
    };

    internal static string? RecentError(string error)
    {
        if (Regex.IsMatch(error, @"\A(Startup|Instance|Activate|Graphics|Window|Running) 0x[0-9A-F]{8}\z"))
            return error;
        var match = Regex.Match(error,@"\A(Graphics 0x80070002 (?:Bundle|Renderer|Native|Runtime|Other)) ([a-f0-9]{32})\z");
        if (!match.Success) return null;
        bool current = match.Groups[2].Value == typeof(FeedbackReport).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        return match.Groups[1].Value + (current ? " SameBuild" : " OtherBuild");
    }

    public static string Build(BatteryDevice[] devices, string[] trace)
    {
        var app = typeof(FeedbackReport).Assembly;
        var lines = new List<string> {
            $"Deno {app.GetName().Version} build {app.ManifestModule.ModuleVersionId.ToString("N").Substring(0,8)}",
            $"Windows {WindowsVersion()} x64={Environment.Is64BitProcess}"
        };
        // Never read the raw launch log, exception messages, arbitrary product names or HID paths.
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DenoBattery", "last-error.txt");
            var info = new FileInfo(path);
            if (info.Exists && info.Length <= 64 && info.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-7))
            {
                if (RecentError(File.ReadAllText(path)) is string error)
                    lines.Add("last error (7d) " + error);
            }
        }
        catch (Exception) { }
        var rows = WidgetState.From(devices, []).Rows;
        foreach (var d in devices)
        {
            var selected = rows.FirstOrDefault(row => row.Kind == d.Kind && (d.Kind != DeviceKind.Gamepad || row.Id == d.Id));
            string status = selected?.Id == d.Id ? "panel" : selected == null ? "hidden" : "lower-priority";
            string code = UsbProfiles.HardwareId(d.Id) is string id && Regex.IsMatch(id, @"\A" + Code + @"\z") ? id : "-";
            string? bluetooth = d.Connection == Connection.Bluetooth || d.Id.StartsWith("headset:",StringComparison.Ordinal)
                ? d.Kind switch {
                    DeviceKind.Keyboard when d.Name == "V83P" => "V83P",
                    DeviceKind.Keyboard => InputIdentity.BluetoothKeyboard(d.Name),
                    DeviceKind.Earbuds when BluetoothBatteryService.IsAudio(BluetoothBatteryService.Model(d.Name)) =>
                        BluetoothBatteryService.Model(d.Name),
                    _ => null
                } : null;
            string model = UsbProfiles.RazerModel(code) ?? VerifiedModel(code, d.Name) ?? bluetooth ?? InputIdentity.KnownModel(d.Name) ?? "-";
            string level = d.Percent is >= 0 and <= 100 ? (d.Estimated ? "~" : "") + d.Percent.Value : d.Band?.ToString() ?? "-";
            lines.Add($"{status} {d.Kind} {code} {d.Connection} {d.Age} {level} model={model}");
        }
        foreach (var kind in new[]{DeviceKind.Mouse,DeviceKind.Keyboard})
            if (!rows.Any(d=>d.Kind==kind && d.Id.Length!=0)) lines.Add($"empty {kind}");
        lines.AddRange(trace.Where(line => line.Length <= 200 && TracePattern.IsMatch(line)));
        string text = string.Join("\r\n", lines);
        return text.Length <= 6000 ? text : text.Substring(0,text.LastIndexOf("\r\n",5980,StringComparison.Ordinal)) + "\r\n[truncated]";
    }

    public byte[] Serialize()
    {
        using var buffer = new MemoryStream();
        new DataContractJsonSerializer(typeof(FeedbackReport)).WriteObject(buffer, this);
        return buffer.ToArray();
    }

    // Probe without sending user data. Once POST starts the issue may exist even
    // if the response is lost, so do not retry the report through the other host.
    internal static async Task<string> SelectHost(HttpClient client,CancellationToken token=default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var check = await client.GetAsync(Worker + "/health", timeout.Token);
            if (check.StatusCode == HttpStatusCode.OK &&
                await check.Content.ReadAsStringAsync() == "Deno Feedback v1") return Worker;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException)
        {
            // Some networks block workers.dev but allow pages.dev.
        }
        return Gateway;
    }

    public async Task<string> Send(HttpClient client)
    {
        Ticket = null;
        if (!HasDetails) return "empty";
        string host = await SelectHost(client);
        using var content = new ByteArrayContent(Serialize());
        content.Headers.ContentType = new("application/json");
        using var reply = await client.PostAsync(host + "/v1/feedback", content);
        if ((int)reply.StatusCode == 429) return "limit";
        if (reply.StatusCode == HttpStatusCode.ServiceUnavailable) return "offline";
        if (reply.StatusCode != HttpStatusCode.Created) return "failed";
        string number = await reply.Content.ReadAsStringAsync();
        if (Verification!=null && reply.Headers.TryGetValues("X-Deno-Check",out var tickets))
        {
            var values=tickets.ToArray();
            if (values.Length==1 && CheckJob.TicketValid(values[0])) Ticket=values[0];
        }
        return Regex.IsMatch(number, @"\A[1-9][0-9]{0,9}\z") ? "#" + number : "failed";
    }
}
