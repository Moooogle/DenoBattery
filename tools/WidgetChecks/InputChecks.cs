using DenoBattery;

static class InputChecks
{
    const InputFunctions Mouse = InputFunctions.Mouse, Keyboard = InputFunctions.Keyboard, Both = Mouse | Keyboard;
    const string Hero = @"USB\VID_046D&PID_C08B\unit1";
    const string Generic = @"USB\VID_1234&PID_5678\unit2";
    public const string Fs68 = "Flydigi FS68 Multi-Hall Gaming Keyboard";

    public static BatteryDevice? Usb(string name, InputFunctions functions, string id = Generic,
        bool systemPort = false, bool mobile = true)
    {
        var input = new PhysicalInput(id);
        input.Observe(functions, name, "", systemPort);
        return input.Resolve(mobile);
    }

    public static void Run(Action<bool, string> check)
    {
        var razer = Usb("Razer DeathAdder V3 Pro", Both)!;
        var rapid = Usb("PRO X RAPID", Both, @"USB\VID_1111&PID_2222\two")!;
        check(WidgetState.From([rapid, razer], []).Rows.SequenceEqual(new[] { razer, rapid }) &&
              razer is { Kind: DeviceKind.Mouse, Connection: Connection.Usb, Percent: null } &&
              rapid is { Kind: DeviceKind.Keyboard, Connection: Connection.Wired },
            "两款复合设备分别占据鼠标和键盘行，不虚构雷蛇电量");
        var hints = new List<WidgetArtwork.NameTip>();
        using (var panel = WidgetArtwork.Render(WidgetState.From([rapid,razer], []), false, false, tips: hints))
            check(hints.Count == 0, "无电量条的雷蛇和罗技型号完整显示，不必悬停");
        check(Usb("", Keyboard, @"USB\VID_1532&PID_00B6\a")?.Name == razer.Name &&
              Usb("", Mouse, @"USB\VID_046D&PID_C35B\b")?.Name == rapid.Name &&
              Usb("DeathAdder   V3 Pro", Keyboard)?.Kind == DeviceKind.Mouse &&
              Usb("Logitech G PRO X TKL RAPID", Mouse)?.Kind == DeviceKind.Keyboard &&
              Usb("PRO X", Both) == null && Usb("PRO X RAPID Clone", Both) == null,
            "编号兜底、单接口缺失、别名与相似型号");
        var dongle = Usb("Razer DeathAdder V3 Pro", Both, @"USB\VID_1532&PID_00B7\c")!;
        check(Usb("Wireless-Receiver", Both, @"USB\VID_249A&PID_5C2F\a") is
            { Kind:DeviceKind.Mouse, Name:"", Online:false, Percent:null, Connection:Connection.Dongle } &&
            Usb("Wireless-Receiver", Keyboard, @"USB\VID_249A&PID_5C2F\b") == null,
            "英菲克 IN9 和 T1 Pro 共用接收器，只显示接收器状态，不猜型号和电量");
        check(dongle is { Kind: DeviceKind.Mouse, Online:false, Percent:null, Connection:Connection.Dongle } &&
              WidgetState.From([rapid,dongle], []).Rows[0] == dongle &&
              WidgetState.From([dongle, razer], []).Rows[0] == razer &&
              Usb("Razer DeathAdder V3 Pro", Both, @"USB\VID_1532&PID_00B3\d") == null,
            "专用接收器不假报在线，插线优先，共用接收器不猜型号");
        var hero = Usb("G502 HERO", Both, Hero)!;
        check(hero is { Kind: DeviceKind.Mouse, Connection: Connection.Wired, Name: "G502 HERO",
            Percent: null, Online: true } && Usb("G502 HERO", Both)?.Kind == DeviceKind.Mouse,
            "G502 HERO 的宏按键不会创建键盘，型号与硬件编号可独立识别");
        check(Usb("HID Keyboard Device", Keyboard, Hero.ToLowerInvariant()) is
            { Name: "G502 HERO", Kind: DeviceKind.Mouse } &&
            Usb("G502 SE HERO", Mouse, Hero)?.Name == "G502 SE HERO" &&
            Usb("", Both, @"USB\VID_046D&PID_C08B0\unit") == null,
            "只剩宏接口时按精确编号识别，保留 SE 版本并拒绝相似编号");
        check(Usb("G502 LIGHTSPEED", Mouse, @"USB\VID_046D&PID_C08D\other")?.Connection == Connection.Usb &&
            Usb("G502 X PLUS", Both)?.Connection != Connection.Wired,
            "同系列的无线版和充电模式不套用 HERO 有线状态");
        foreach (bool reverse in new[] { false, true })
        {
            var input = new PhysicalInput(Generic);
            foreach (var fn in reverse ? new[] { Mouse, Keyboard, Keyboard } : new[] { Keyboard, Mouse, Mouse })
                input.Observe(fn, "USB Composite Device", fn == Mouse ? "G502 HERO" : "HID Keyboard Device", false);
            check(input.Resolve(true) is { Kind: DeviceKind.Mouse, Name: "G502 HERO", Connection: Connection.Wired },
                $"复合设备多接口去重，保留有效接口名，反向枚举={reverse}");
        }
        check(Usb("Keychron M3", Both)?.Kind == DeviceKind.Mouse &&
              Usb("Keychron", Both) == null && Usb("Gaming Mouse", Both)?.Kind == DeviceKind.Mouse &&
              Usb("G502 LIGHTSPEED", Both) is { Kind: DeviceKind.Mouse, Connection: Connection.Usb },
            "同品牌的鼠标不会被当成机械键盘，G502 无线版不冒充有线版");
        var fs68 = Usb(Fs68, Both, mobile: false)!;
        check(fs68 is { Name: Fs68, Kind: DeviceKind.Keyboard, Connection: Connection.Wired, Online: true, Percent: null } &&
              Usb("Flydigi FS68 Gaming Keyboard", Keyboard)?.Connection == Connection.Wired &&
              Usb("  FLYDIGI   fs68  ", Both) is { Kind: DeviceKind.Keyboard, Connection: Connection.Wired },
            "飞智 FS68 原始 USB 名称、短名称和复合接口均识别为有线键盘");
        var composite = new PhysicalInput(Generic);
        composite.Observe(Mouse, "USB Composite Device", "HID-compliant mouse", false);
        composite.Observe(Keyboard, "USB Composite Device", Fs68, false);
        check(composite.Resolve(false) == fs68 && Usb(Fs68, Mouse) == null &&
              Usb(Fs68, Keyboard, systemPort: true) == InputIdentity.BuiltIn,
            "FS68 可从键盘接口识别，保留系统内置判断，不把单独的鼠标接口当键盘");
        var receiver = new PhysicalInput(Generic);
        receiver.Observe(Keyboard, "USB Receiver", Fs68, false);
        check(receiver.Resolve(false) == null &&
              Usb("Flydigi FS68 Wireless Keyboard", Both)?.Connection == Connection.Usb &&
              Usb("Flydigi FS68 Pro Gaming Keyboard", Both)?.Connection == Connection.Usb &&
              Usb("Flydigi FS680 Gaming Keyboard", Both)?.Connection == Connection.Usb &&
              Usb("Flydigi FS68 Receiver", Both) == null && Usb(Fs68, Both, @"USB\VID_373B&PID_124F\unit") == null,
            "FS68 有线规则不匹配无线、近似型号或专用接收器");
        check(Usb("Keychron Q1", Both)?.Kind == DeviceKind.Keyboard &&
              Usb("无线键盘", Keyboard)?.Connection == Connection.Usb &&
              Usb("Wireless Keyboard", Keyboard)?.Connection == Connection.Usb,
            "复合机械键盘保留身份，多模不推断有线");
        check(Usb("USB Optical Mouse", Mouse) is { Connection: Connection.Wired, Name: "", Online: true } &&
              Usb("有线鼠标", Mouse)?.Kind == DeviceKind.Mouse &&
              Usb("Model 7", Mouse)?.Connection == Connection.Usb,
            "中英文有线鼠标，只有型号时不假定为有线");
        var conflict = new PhysicalInput(Generic);
        conflict.Observe(Mouse, "", "Unrelated Mouse", false);
        conflict.Observe(Keyboard, "", "Unrelated Keyboard", false);
        check(conflict.Resolve(true) == null && Usb("USB Keyboard", Both) == null &&
              Usb("USB Keyboard", Keyboard, Generic)?.Id != Usb("USB Keyboard", Keyboard, Generic + "A")?.Id,
            "同父级冲突时跳过，两个同型号设备保留不同身份");
        check(Usb("Unknown Z", Both) == null && Usb("", Both) == null && Usb("Keyboard Mouse Combo", Both) == null &&
              Usb("Gaming Mouse", Keyboard) == null && Usb("Gaming Keyboard", Mouse) == null,
            "复合身份不明、键鼠套装和接口名称冲突不猜类型");
        var g87 = Usb("MCHOSE G87", Both, @"USB\VID_41E4&PID_2201\keyboard");
        check(g87 is { Kind: DeviceKind.Keyboard, Connection: Connection.Usb, Name: "MCHOSE G87" } &&
            WidgetState.From([InputIdentity.BuiltIn, g87], []).Rows is [{ Id: "" }, { Name: "MCHOSE G87" }] &&
            Usb("", Mouse, @"USB\VID_41E4&PID_2201\keyboard") == null,
            "G87 宏鼠标接口不占鼠标行，未取得电量时外接键盘优先于内置键盘");
        check(Usb("USB Receiver", Both) == null && Usb("Logi Bolt", Mouse) == null &&
              Usb("无线接收器", Keyboard) == null && Usb("KVM", Both) == null &&
              Usb("Dongle", Mouse) == null &&
              UsbProfiles.Codes.Where(code => UsbProfiles.RazerModel(code) == null &&
                  code is not ("41E4:2201" or "249A:5C2F" or "A8A5:2255" or "248D:5B5F" or "1D57:FA65" or "32C2:0018"
                      or "2717:50A8" or "2717:50A9" or "3554:FB35" or "3554:FB36" or "32C2:0027"
                      or "088D:052F" or "1EA7:0066")).All(code => Usb("Keyboard", Both,
                @"USB\VID_" + code.Replace(":", "&PID_") + @"\device") == null),
            "已适配的设备走原协议，接收器和切换器不会额外显示成键鼠");
        check(Usb("Touchpad", Mouse) == null && Usb("Precision Trackpad", Mouse) == null &&
              Usb("USB Headset", Keyboard) == null && Usb("Gamepad", Mouse) == null &&
              Usb("Device", Mouse | InputFunctions.Other) == null && Usb("Touchpad Keyboard", Both)?.Kind == DeviceKind.Keyboard &&
              InputIdentity.OtherUsage("HID_DEVICE_UP:000d_U:0005") &&
              !InputIdentity.OtherUsage("HID_DEVICE_UP:0001_U:0002"),
            "触摸板、手柄、耳机快捷键不占键鼠行，保留带触摸板的键盘");
        var builtin = InputIdentity.BuiltIn;
        const string acpi = @"ACPI\PNP0303\one";
        check(InputIdentity.InternalTransport("i8042prt", true) && InputIdentity.InternalTransport("HIDI2C", false) &&
              !InputIdentity.InternalTransport("kbdhid", true) && !InputIdentity.InternalTransport(null, false) &&
              Usb("", Keyboard, acpi, true) == builtin && Usb("", Keyboard, acpi, false) == null &&
              Usb("", Keyboard, acpi, true, false) == null && Usb("", Both, acpi, true) == null,
            "只在便携设备上采信实际的内置键盘节点，排除桌面 PS/2 和触摸板兼容键");
        check(Usb("USB Keyboard", Keyboard, systemPort: true) == builtin &&
              Usb("USB Keyboard", Keyboard)?.Connection == Connection.Wired &&
              Usb("Touchpad", Mouse, systemPort: true) == null &&
              Usb("USB Mouse", Mouse, systemPort: true) == null,
            "按系统容器区分内置 USB 键盘和外接键盘，内置指针不占鼠标行");
        var zh = UiText.For(Language.Chinese);
        var en = UiText.For(Language.English);
        check(zh.ConnectionLabel(fs68) == "有线" && zh.Description(fs68) == Fs68 + " · 有线" &&
              en.ConnectionLabel(fs68) == "Wired" && en.Description(fs68) == Fs68 + " · Wired",
            "FS68 在面板和菜单中显示有线，保留键盘全名");
        var usb = Usb("Model 7", Keyboard)!;
        check(zh.ConnectionLabel(usb) == "USB 已连接" && zh.Description(usb) == "Model 7 · USB 已连接" &&
              en.ConnectionLabel(usb) == "USB connected" && en.Description(usb) == "Model 7 · USB connected" &&
              zh.Description(razer) == "Razer DeathAdder V3 Pro · USB 已连接",
            "仅确认 USB 连接时面板和菜单显示连接状态，不重复或误报不支持");
        check(zh.ConnectionLabel(dongle) == "暂不支持读取电量" &&
              zh.Description(dongle).Contains("接收器已连接 · 暂不支持读取电量") &&
              en.Description(dongle).Contains("USB receiver · Battery unsupported") &&
              en.ConnectionLabel(dongle) == "Battery unsupported",
            "专用接收器未匹配电量接口时提示不支持，菜单保留连接方式");
        var headset = new BatteryDevice("headset", "MOMENTUM 4", DeviceKind.Earbuds, 70);
        var laptop = WidgetState.From([builtin, headset, hero], []);
        check(laptop.Rows.SequenceEqual(new[] { hero, builtin, headset }) && laptop.OnlineCount == 3 &&
              zh.Description(hero) == "G502 HERO · 有线" && zh.Description(builtin) == "键盘 · 内置" &&
              en.Description(builtin) == "Keyboard · Built-in" && laptop.Mood == Mood.Normal,
            "截图场景三行顺序与中英文文案正确，耳机独立显示 70%");
        foreach (var ui in new[] { zh, en })
        {
            using var panel = WidgetArtwork.Render(laptop, false, false, ui: ui);
            check(Enumerable.Range(186, 100).All(x => panel.GetPixel(x, 183) == SkiaSharp.SKColors.White &&
                panel.GetPixel(x, 217) == SkiaSharp.SKColors.White) && panel.GetPixel(204, 251) != SkiaSharp.SKColors.White,
                $"有线和内置键鼠均无电量条，耳机保留电量条，英文={ui.English}");
        }
        var ext = Usb("USB Keyboard", Keyboard)!;
        var wireless = new BatteryDevice("wireless", "K", DeviceKind.Keyboard, 0, Connection.Receiver);
        var sleeping = new BatteryDevice("sleeping", "", DeviceKind.Mouse, null, Connection.Receiver);
        check(WidgetState.From([builtin, ext, wireless, hero, sleeping], []).Rows.SequenceEqual(new[] {hero, wireless}) &&
              WidgetState.From([builtin, ext], []).Rows[1] == ext && WidgetState.From([builtin], []).Rows[1] == builtin &&
              WidgetState.From([builtin], []).Rows[0].Id.Length == 0,
            "真实 0% 优先，休眠接收器不挤掉有线鼠标，拔掉外接键盘回到内置键盘");
        var history = new ReadingHistory();
        var present = wireless with { Percent=null, ShowReceiver=true };
        var saved = new ReadingHistory();
        saved.Restore(present, 12, 0);
        var restored = WidgetState.From(saved.Merge([builtin,present], 1), []);
        check(restored.Rows[1] is { Id:"wireless", Age:ReadingAge.Historical, Online:false, Low:false } &&
              restored.OnlineCount==1 && restored.Mood==Mood.Unknown &&
              zh.Description(restored.Rows[1]).Contains("上次电量 12%") &&
              WidgetState.From(saved.Merge([builtin], 2), []).Rows[1]==builtin,
            "笔记本保留仍插着的外接键盘上次读数，拔除后回到内置，不把历史值当在线或低电量");
        saved.Merge([wireless], 10);
        var warm = saved.Merge([builtin,present], 90_010);
        check(WidgetState.From(warm, []).Rows[1] is { ShowReceiver:true, Percent:0, Age:ReadingAge.Historical } &&
              WidgetState.From([..warm,fs68], []).Rows[1]==fs68 &&
              WidgetState.From(saved.Merge([builtin,present with { ShowReceiver=false }], 90_011), []).Rows[1]==builtin,
            "本次扫描确认的接收器身份优先于历史标记，有线键盘优先于过期读数");
        var fresh = wireless with { Id="other", Percent=75 };
        check(WidgetState.From([wireless with { Age=ReadingAge.Recent },fresh], []).Rows[1]==fresh &&
              WidgetState.From([fresh,wireless], []).Rows[1]==wireless,
            "同类设备优先本次实测，均有新读数时保留最低电量优先");
        history.Merge([wireless, hero], 0);
        check(history.Merge([builtin], 1).SequenceEqual(new[] { builtin }) &&
              !history.Merge([], 2).Any(d => d.ConnectionOnly),
            "更换键盘后不继承旧电量，拔掉有线设备不留下幽灵连接");
        foreach (bool reverse in new[] { false, true })
        {
            var bt = new BluetoothReadings();
            foreach (var kind in reverse ? new[] {DeviceKind.Mouse, DeviceKind.Keyboard} :
                new[] {DeviceKind.Keyboard, DeviceKind.Mouse})
            {
                bt.Observe("a", "node", kind, "Macro Mouse", 45);
                bt.Observe("b", "node", kind, "Unknown", 12);
                bt.Observe("c", "node", kind, "K1", 80);
            }
            bt.Observe("c", "node", DeviceKind.Keyboard, "", null, true);
            var devices = new List<BatteryDevice>();
            bt.Apply(devices);
            check(devices.Count == 2 && devices.Any(d => d.Kind == DeviceKind.Mouse && d.Percent == 45) &&
                  devices.Any(d => d.Kind == DeviceKind.Keyboard && d.Percent == 80),
                $"蓝牙复合设备优先使用明确类别，冲突不取首个接口，反向枚举={reverse}");
        }
    }
}
