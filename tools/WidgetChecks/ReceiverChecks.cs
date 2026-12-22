using DenoBattery;

static partial class UsbChecks
{
    static void ReceiverChecks(Action<bool,string> check)
    {
        MultiModeChecks(check);
        ReceiverLayoutChecks(check);
        var epos = Port(0xffff,1,107);
        var dongle = Target("1395:0303",epos);
        var cable = Target("1395:0101",epos);
        byte[] E(string hex) => Packet(107,Hex("01 EB FE 01 00 04 00 " + hex));
        var link = E("01 00 04 00 7A 00 01 00 09 00");
        var online = E("00 00 06 00 35 00 01 00 09 00 01 00");
        var offline = E("00 00 06 00 20 00 01 00 09 00 00 00");
        var ask = E("05 00 04 00 A5 00 12 00 03 00");
        var wired = E("01 00 04 00 A5 00 12 00 03 00");
        var forty = E("04 00 06 00 5F 00 12 00 03 00 28 00");
        var wiredForty = E("00 00 06 00 5F 00 12 00 03 00 28 00");
        check(Replay(dongle,(link,online),(ask,forty)) == 40 && Replay(cable,(wired,wiredForty)) == 40 &&
            Replay(dongle,(link,offline)) == null && Replay(dongle,(link,null)) == null &&
            Replay(dongle,(link,online),(ask,wiredForty)) == null &&
            cable.Reading(null) is { Connection:Connection.Usb, Percent:null },
            "EPOS H3PRO 有线和无线 40% 报文，离线时不继续查询，拒绝错地址");
        var linked = WidgetState.From(Session(dongle,q => q!.SequenceEqual(link) ? [online] : []),[]);
        var idle = WidgetState.From(Session(dongle,q => [offline]),[]);
        check(linked.Rows[2] is {Name:"EPOS H3PRO Hybrid", Online:true, Percent:null} &&
            idle.Rows.Length == 2 && idle.OnlineCount == 0,
            "EPOS 已确认在线但电量超时仍显示耳机，仅插入无线接收器不显示");
        forty[17]++;
        check(Replay(dongle,(link,online),(ask,forty)) == null &&
            UsbProfiles.Match(dongle.Code,[epos,epos]) == null &&
            UsbProfiles.Match(dongle.Code,[epos with { Path="hid&mi_02" }]) == null &&
            UsbProfiles.Match(dongle.Code,[epos with { Output=106 }]) == null,
            "EPOS 只走唯一 107 字节接口，拒绝 CRC 错误");

        var mi2 = Port(1,0,33) with { Path="hid&mi_02" };
        var xc = Target("249A:5C2F",mi2,Port(0xffef,0,64,64));
        var status = Packet(33,0,16);
        var sample = Packet(33,Hex("00 10 00 01 0B 4E 36 32 34 84 01 11 01 00 5F 01"));
        sample[32] = 0xe1;
        check(Replay(xc,(null,Packet(33,0,192,1,67,0))) == 67 &&
            Replay(xc,(null,null),(status,sample)) == 95 &&
            Replay(xc,(null,null),(status,status)) == null &&
            UsbProfiles.Match(xc.Code,[mi2 with { Usage=2 }]) == null &&
            UsbProfiles.Match(xc.Code,[mi2,mi2 with { Page=0xff01,Usage=16 }]) == null,
            "IN9 同系列先听推送再查状态，回放 95%，排除标准鼠标、升级及重复接口");
        sample[14] = 44;
        check(Replay(xc,(null,null),(status,sample)) == null &&
            Replay(xc,(null,Packet(33,0,192,1,0,0)),(status,null)) == null,
            "249A 拒绝坏校验、休眠占位与超时");

        var feature = Target("248D:5B5F",Port(0xff00,1,0,33) with {Path="hid&mi_01"});
        var captured = Hex("0C 01 20 00 01 01 10 00 4D 30 35 37 70 01 00 25 56 02 4C 00 FF 01 00 00 A5 29 30 FF FF 01 07 80 25");
        BatteryDevice FeatureRead(int offset, byte value) => Session(feature,q => {
            if (q == null || !q.SequenceEqual(Packet(33,12,1,32,0,q[4]))) throw new Exception("XC request");
            var b = captured.ToArray();
            b[4] = q[4];
            b[offset] = value;
            return [b];
        }).Single();
        check(feature.Feature && FeatureRead(18,76) is { Name:"AULA SC580SE", Percent:76 } &&
            FeatureRead(21,0).Percent == null && FeatureRead(8,0).Percent == null &&
            FeatureRead(4,0).Percent == null && FeatureRead(19,2).Percent == null,
            "SC580SE 回放 76%，校验序号、在线位、型号及满电状态");
        var passive = Target("1D57:FA65", new HidPort("hid&mi_02",10,0,5,0,0));
        check(passive.Passive && Replay(passive,(null,Hex("03 10 40 01 63"))) == 99 &&
            Replay(passive,(null,Hex("03 93 40 01 53"))) == 83 &&
            Replay(passive,(null,Hex("03 10 40 02 64"))) == null &&
            Replay(passive,(null,Hex("03 FF 40 01 44"))) == null &&
            Replay(passive,(null,Hex("03 74 41 01 64")),(null,Hex("03 74 41 01 38"))) == 56,
            "FA65 全程只监听，过滤未知型号、充电占位和重连假满电");

        var port = mi2 with {Page=0xff01,Usage=16,Input=64,Output=64,Product="EWEADN E7 PRO"};
        var e7 = Target("A8A5:2255",port);
        var awake = Packet(64,240,237,1,2);
        var ping = Packet(64,240,237,1);
        var query = Packet(64,240,48,165,11,46,1,1,1);
        byte[] Level(byte value) => Packet(64,240,48,165,(byte)(49+value),46,1,1,1,value,0);
        check(Replay(e7,(ping,awake),(query,Level(73))) == 73 &&
            Replay(e7,(ping,awake),(query,Level(100))) == null &&
            Replay(e7,(ping,Packet(64,240,237,1,1))) == null && Replay(e7,(ping,ping)) == null &&
            Replay(e7,(ping,awake),(query,query)) == null && e7.Reading(null).Name == "EWEADN E7 PRO" &&
            UsbProfiles.Match(e7.Code,[port with { Product="Other" }]) == null,
            "E7 PRO 识别型号，仅接受在线有效回复，拒绝恒定满电和回显");
        var legacy = Target(e7.Code,port with {Input=65,Output=65,Product="USB Receiver"});
        check(Replay(legacy,(Packet(65,0,85,48,165,11,46,1,1,1),
            Packet(65,Hex("00 AA 30 A5 0B 0A 01 01 01 2E 00")))) == 46,
            "共用 A8A5:2255 的 65 字节 G7 协议与 64 字节请求分离");

        var by = Target("3554:FA09",Port(0xff02,2,20),Port(0xff04,2,0,8));
        var first = Packet(20,19,74,1); first[19] = 94;
        var alternate = Packet(20,19,74,0); alternate[19] = 93;
        var delayed = Packet(20,19,74,0,0,2,76,1); delayed[19] = 172;
        check(Replay(by,(first,null),(alternate,delayed)) == 76 &&
            Replay(by,(first,Packet(20,19,74,1,0,2,61,1))) == 61 &&
            Replay(by,(first,first),(alternate,alternate)) == null,
            "F99 同系列首包超时后切换查询，拒绝两次回显，不重复查询已有读数");
        var turbo = Target("3837:600A",Port(0xff82,1,64),Port(0xff90,1,64));
        check(turbo.Port.Page == 0xff90 && Replay(turbo,(Packet(64,85,101,1),Packet(64,85,101,30,2))) == 30 &&
            Replay(turbo,(Packet(64,85,101,1),Packet(64,85,101,30,3))) == null &&
            UsbProfiles.Match(turbo.Code,[Port(0xff82,1,64)]) == null,
            "V9 Turbo+ 同时有两个厂商接口时只使用 FF90，排除外接电源冻结值");
        ReceiverIdentity(check);
        CompositePanels(check);
    }

    static void CompositePanels(Action<bool,string> check)
    {
        const InputFunctions both = InputFunctions.Mouse | InputFunctions.Keyboard;
        BatteryDevice Usb(string code) => InputChecks.Usb("", both,
            @"USB\VID_" + code.Replace(":", "&PID_") + @"\test") ?? throw new Exception(code);
        var builtin = InputIdentity.BuiltIn;
        var external = WidgetState.From([builtin, Usb("4C4A:9002"), Usb("A8A5:2255")],[]);
        check(external.Rows is [{Kind:DeviceKind.Mouse, Connection:Connection.Dongle, Online:false},
            {Kind:DeviceKind.Keyboard, Connection:Connection.Dongle, Online:false}] &&
            external.OnlineCount == 1 && external.Rows.All(d => d.Name.Length == 0 && d.Percent == null),
            "复合键鼠与内置键盘并存时分别显示两个接收器，未报型号不猜测");
        var conflicting = new PhysicalInput(@"USB\VID_A8A5&PID_2255\unit");
        conflicting.Observe(InputFunctions.Mouse, "", "EWEADN E7 PRO", false);
        conflicting.Observe(InputFunctions.Keyboard, "", "Different device", false);
        check(conflicting.Resolve(true) is {Name:"", Kind:DeviceKind.Mouse, Online:false},
            "共用鼠标接收器的接口名称冲突时保留接收器，丢弃不确定的型号");
        var wired = WidgetState.From([Usb("2E3C:C365"), builtin, Usb("248D:5B5F")],[]);
        check(wired.Rows is [{Kind:DeviceKind.Mouse, Online:false, Connection:Connection.Dongle},
                {Name:"WIN 60 HE", Connection:Connection.Wired, Percent:null}] &&
            InputChecks.Usb("", both | InputFunctions.Other, @"USB\VID_248D&PID_5B5F\unit") == null &&
            InputChecks.Usb("", InputFunctions.Keyboard, @"USB\VID_1D57&PID_FA65\unit") == null,
            "WIN 60 HE 和 248D 在厂商接口不可用时仍各有一行，排除其他类型");
        var v9 = Target("291D:385D", Port(0xff22,1,0,64), Port(0xff21,1,2,16),
            Port(0xff82,1,64), Port(0xff90,1,64,0,"MCHOSE V9 PRO"));
        var idle = Session(v9, _ => []).Single();
        foreach (var model in new[] {"MCHOSE S9 PRO","MCHOSE G9","MCHOSE V9"})
        {
            HidPort[] controls = [v9.Port with {Product=""}, Port(0xff22,1,0,64,model)];
            check(UsbProfiles.Match(v9.Code,controls) == null &&
                UsbProfiles.FixedHeadset(v9.Code,controls) is {Online:false, Percent:null} known && known.Name == model,
                model + " 与 V9 PRO 同编号，但不发送电量命令");
        }
        HidPort[] ports = [new("macro",1,6,16,0,0), new("sleep",1,128,2,0,0),
            new("media",12,1,3,0,0), Port(0xff1c,0x92,64), Port(1,0,33),
            new("pointer",1,2,8,0,0), new("keyboard",1,6,9,2,65)];
        const string ev = "320F:5088";
        var keyboard = UsbProfiles.KeyboardReceiver(ev,ports)!;
        var all = WidgetState.From([Usb("1D57:FA65"),keyboard,idle],[]);
        check(UsbProfiles.Match(ev,ports) == null &&
            all.Rows is [{Kind:DeviceKind.Mouse},{Kind:DeviceKind.Keyboard},{Kind:DeviceKind.Earbuds}] &&
            all.OnlineCount == 0 && all.Rows.All(d => d.Id.Length > 0 && d.Percent == null) &&
            UsbProfiles.KeyboardReceiver(ev,[..ports,ports[3]]) == null &&
            UsbProfiles.KeyboardReceiver(ev,ports.Where(p => p.Usage != 0).ToArray()) == null &&
            UsbProfiles.KeyboardReceiver("320F:5055",ports) == null,
            "FA65、无 FFEF 的 5088 键盘与 V9 接收器同时显示，不猜型号、在线或电量");
        foreach (string code in new[] {"248D:5B5F","1D57:FA65","A8A5:2255"})
        {
            var first = Usb(code);
            var second = first with { Id = first.Id + "-2" };
            var seen = new List<BatteryDevice> {first,second};
            DeviceReader.RemoveInputFallback(seen, first.Id.Substring(4).ToLowerInvariant());
            check(seen.SequenceEqual(new[]{second}), code + " 协议命中只移除同一物理接收器的占位行");
        }
        var active = Session(v9, _ => [Packet(64,85,101,49,2)]).Single();
        var history = new ReadingHistory();
        history.Merge([active],0);
        var expired = history.Merge([idle],90_001).Single();
        check(v9.Port.Page == 0xff90 && idle is { Name:"MCHOSE V9 PRO", Online:false, Percent:null } &&
            WidgetState.From([idle],[]).Rows.Length == 3 && expired == idle &&
            UiText.For(Language.Chinese).ConnectionLabel(idle) == "接收器已连接" &&
            UiText.For(Language.English).ConnectionLabel(idle) == "Receiver connected" &&
            active is { Percent:49, Online:true, ShowReceiver:false },
            "V9 PRO 回复超时、过期只显示接收器，收到有效电量后恢复在线");
        var report = FeedbackReport.Build([..wired.Rows,
            new(@"HID\VID_291D&PID_385D\test", "MCHOSE V9 PRO", DeviceKind.Earbuds, 42),
            new(@"HID\VID_248D&PID_5B5F\test", "AULA SC580SE Alice", DeviceKind.Mouse, 66),
            new(@"HID\VID_1234&PID_5678\test", "AULA SC580", DeviceKind.Mouse, 67)],[]);
        check(report.Contains("model=WIN 60 HE") && report.Contains("model=MCHOSE V9 PRO") &&
            !report.Contains("AULA") && !report.Contains("Alice") && !report.Contains(@"\test"),
            "诊断只补充与编号一致的已知型号，不夹带自定义名称或实例路径");
    }

    static void ReceiverIdentity(Action<bool,string> check)
    {
        const InputFunctions both = InputFunctions.Mouse | InputFunctions.Keyboard;
        var win = InputChecks.Usb("WIN 60 HE",both,@"USB\VID_2E3C&PID_C365\device");
        var mi = InputChecks.Usb("",both,@"USB\VID_2717&PID_50A9\device");
        check(win is {Kind:DeviceKind.Keyboard, Connection:Connection.Wired, Percent:null} &&
            mi is {Name:"Xiaomi MK71 Pro",Kind:DeviceKind.Keyboard, Connection:Connection.Usb, Percent:null} &&
            InputChecks.Usb("",both,@"USB\VID_4C4A&PID_9002\device") is {Kind:DeviceKind.Keyboard, Online:false} &&
            InputChecks.Usb("",both,@"USB\VID_1915&PID_1025\device") == null &&
            InputChecks.Usb("AULA F99",both,@"USB\VID_1915&PID_1025\device")?.Kind == DeviceKind.Keyboard,
            "识别 WIN 60 HE、MK71 Pro 和键盘接收器，不凭共享编号猜测 F99");
        var kbd = new HidPort("hid&mi_00",1,6,9,2,0,"2.4G Wireless Receiver");
        var macro = new HidPort("hid&mi_01",1,6,16,0,0);
        var mouse = new HidPort("hid&mi_02",1,2,7,0,0);
        var hs = new HidPort("hid&mi_02",0xffb5,1,8,8,0);
        check(UsbProfiles.HasKeyboardReceiver([kbd,macro,mouse,hs]) &&
            !UsbProfiles.HasKeyboardReceiver([kbd,mouse,hs]) &&
            !UsbProfiles.HasKeyboardReceiver([kbd with {Product="2.4G Mouse"},macro,mouse,hs]),
            "宏碁同系列按整组接口标记键盘接收器，不复制鼠标电量");
        var g2 = UsbProfiles.G2Receiver("35BB:A209",Port(0xff02,2,64));
        check(g2 is {Kind:DeviceKind.Earbuds,Online:false,Percent:null} &&
            WidgetState.From([g2],[]).Rows.Length == 3 &&
            UsbProfiles.G2Receiver("35BB:A009",Port(0xff02,2,17)) == null &&
            UsbProfiles.G2Receiver("35BB:A217",Port(0xff02,2,64)) == null,
            "G2 仅显示接收器状态，不误判耳机在线，不向音效接口发送命令");
        var external = new BatteryDevice("keyboard:unit","",DeviceKind.Keyboard,null,Connection.Dongle);
        var laptop = WidgetState.From([InputIdentity.BuiltIn,external,g2!],[]);
        check(laptop.Rows[1] == external && laptop.OnlineCount == 1 &&
            WidgetState.From([external,mi!],[]).Rows[1] == mi &&
            WidgetState.From([InputIdentity.BuiltIn,external with {Connection=Connection.Receiver}],[]).Rows[1] == InputIdentity.BuiltIn,
            "笔记本显示已识别的外接接收器，真实在线的外接键盘优先，休眠设备不占位");
        foreach (var language in new[] { Language.Chinese, Language.English })
        {
            using var panel = WidgetArtwork.Render(laptop,false,false,ui:UiText.For(language));
            check(panel.GetPixel(204,217) == SkiaSharp.SKColors.White && panel.GetPixel(204,251) == SkiaSharp.SKColors.White,
                $"无电量读数的键盘和 G2 接收器不绘制电量条 · {language}");
        }
        var bt = new BluetoothReadings();
        var known = new HeadsetReader.Device { Address=1,Connected=1,Name="AULA-F99 5.0" };
        var devices = new List<BatteryDevice> { HeadsetReader.ConnectedDevice(known)!,
            HeadsetReader.ConnectedDevice(known with {Address=2,Name="HECATE G2无线版"})! };
        bt.Observe("one",@"BTHENUM\DEV_000000000001\unit",null,"",68);
        bt.Observe("two",@"BTHENUM\DEV_000000000002\unit",null,"",92);
        bt.Apply(devices);
        check(devices is [{Kind:DeviceKind.Keyboard,Percent:68},{Kind:DeviceKind.Earbuds,Percent:92}] &&
            HeadsetReader.ConnectedDevice(known with {Connected=0}) == null &&
            HeadsetReader.ConnectedDevice(known with {Name="AULA-F99 clone"}) == null &&
            HeadsetReader.ConnectedDevice(known with {Name="Acer OKR232"}) is {Online:true,Percent:null},
            "蓝牙 F99 和 G2 按地址补齐 Windows 电量，过滤离线设备和相似名");
    }
}
