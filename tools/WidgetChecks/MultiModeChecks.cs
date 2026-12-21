using DenoBattery;

static partial class UsbChecks
{
    static void MultiModeChecks(Action<bool,string> check)
    {
        var control = Port(0xff02,2,17);
        HidPort[] compx = [control,Port(0xff04,2,0,8),new("p5",0xff05,0,8,0,0),new("p3",0xff03,0,8,0,0),
            new("m0",1,2,8,0,0),new("m1",1,2,8,0,0),new("keys",1,6,9,2,0)];
        var radio = Target("3554:FB35",compx);
        var cable = Target("3554:FB36",compx.Select(p => p with { Path="wired-" + p.Path }).ToArray());
        var status = Packet(17,8,3); status[16] = 0x4a;
        var battery = Packet(17,8,4); battery[16] = 0x49;
        var good = Hex("08 04 00 00 00 02 5F 00 0F F0 00 00 00 00 00 00 E9");
        var sleep = Packet(17,8,3,0,0,0,1,0); sleep[16] = 0x49;
        var dual = WidgetState.From([radio.Reading(null),cable.Reading(95)],[]);
        check(Replay(radio,(status,sleep)) == null && Replay(radio,(status,null),(battery,good)) == 95 &&
            Replay(cable,(battery,good)) == 95 && cable.Reading(null).Connection == Connection.Usb &&
            dual.Rows[0].Id == cable.Port.Path && dual.Rows[0].Name == "" && dual.OnlineCount == 1,
            "FB35 接收器和 FB36 插线同时存在时有效读数优先，休眠不查询电量，不猜品牌");
        check(UsbProfiles.Match(radio.Code,[control]) == null &&
            UsbProfiles.Match(radio.Code,[..compx,control]) == null &&
            UsbProfiles.Match(cable.Code,compx.Where(x => x.Page != 0xff05).ToArray()) == null &&
            Target(radio.Code,compx.Select(p=>p with {Product="AULA V3PRO"}).ToArray()).Reading(45).Name == "AULA V3 Pro",
            "FB35 与 FB36 核对同一物理接口组，拒绝重复控制端口，只认明确型号");
        var mi = Port(0xff1c,0x92,64);
        var mk = Target("2717:50A9",mi);
        // G-HUB 1.1.0.31 keyboard status request. Responses are synthetic.
        var ask = Packet(64,4,0x20,0,0x1a,6);
        var power = Packet(64,4,0x5a,0,0x1a,6,0,0,0,58);
        var keyboard = Session(mk, q => q!.SequenceEqual(ask) ? [ask,power] : []).Single();
        var t1 = Target("249A:5C2F", new HidPort("other&mi_02",1,0,33,33,0));
        var mouse = Session(t1,q => q == null ? [Packet(33,0,0xc0,1,67,0)] : []).Single();
        check(WidgetState.From([keyboard,mouse],[]).Rows is
            [{Kind:DeviceKind.Mouse,Percent:67},{Name:"Xiaomi MK71 Pro", Percent:58}] &&
            !mk.Feature && UsbProfiles.Match(mk.Code,[mi,mi]) == null &&
            UsbProfiles.Match(mk.Code,[mi with { Input=32 }]) == null &&
            UsbProfiles.Match(mk.Code,[mi with { Usage=1 }]) == null &&
            UsbProfiles.Match(mk.Code,[new("hid&mi_02",0xff01,1,0,0,65)]) == null,
            "MK71 Pro 只用原厂 FF1C 键盘指令，与 T1 分别显示，不向鼠标 Feature 接口发送请求");
        var bad = power.ToArray(); bad[7]=0xff;
        int count = 0;
        check(Session(mk,q => { count++; return [q!,bad,Packet(64,4,0x20,0,0x1a,6,0,0,0xfe,58),
            Packet(64,4,0,0,0x1a,6,0,0,0,101), Packet(64,4,0,0,0x1b,6,0,0,0,58),power[..14]]; }).Length == 0 &&
            count == 1 && Session(mk,q => []).Length == 0,
            "小米键盘拒绝静默、回显、设备错误、越界、错命令和短包，不轮试其他命令");
        var wired = Target("2717:50A8",mi);
        check(Session(wired,q => q!.SequenceEqual(ask) ? [Packet(64,4,0x85,0,0x1a,6,0,0,0,100,1)] : [])
            .Single().Percent == 100, "MK71 Pro 另一 USB 编号按原厂格式读取充电中的电量");
        var level = new HidPort("media",12,1,3,0,0);
        var candidate = keyboard with {Percent=null, Connection=Connection.Usb};
        check(DeviceReader.StandardTarget(mk.Code,candidate,[(level,0)]) is {StandardInput:true} &&
            DeviceReader.StandardTarget(mk.Code,candidate,[(level,0),(mi with {Feature=65},2)]) is {StandardInput:false} &&
            DeviceReader.StandardTarget(mk.Code,candidate,[(level,0),(level,0)]) == null &&
            DeviceReader.StandardTarget(mk.Code,candidate,[(level with {Page=1,Usage=6},0)]) == null &&
            DeviceReader.StandardTarget(mk.Code,candidate,[(level with {Input=500},0)]) == null,
            "标准 HID 优先 Feature，电量快照排除键盘按键、重复接口和越界报告");

        var aulaPort = new HidPort("hid&mi_01",0xff00,1,8,0,520);
        var aula = Target("258A:010C",aulaPort,aulaPort with { Feature=6 });
        var identity = Packet(520,6,0x82,1,0,1,0,6);
        var query = Packet(520,6,0x87,2,0,1,0,2);
        BatteryDevice[] Aula(byte high,byte low,byte percent,byte flag) => Session(aula,q =>
            q!.SequenceEqual(identity) ? [Packet(520,6,0x82,1,0,1,0,6,0,3,0,0,0,high,low)] :
            q!.SequenceEqual(query) ? [query,Packet(520,6,0x87,2,0,1,0,2,0,percent,flag)] : []);
        check(Aula(0,0xa4,63,0x10) is [{Name:"AULA F99",Percent:63}] &&
            Aula(1,0x58,92,0x11) is [{Name:"AULA F99 Pro",Percent:92}] &&
            Aula(0,0x58,55,1).Length == 0 && Aula(0,0xa4,101,1).Single().Percent == null &&
            Aula(0,0xa4,55,0xff).Single().Percent == null && Session(aula,q => [q!]).Length == 0 &&
            UsbProfiles.Match(aula.Code,[aulaPort,aulaPort]) == null,
            "F99 和 F99 Pro 有线先核实型号再查电量，模拟读数，拒绝共享编号其他型号");
        var by = Target("3554:FA09",Port(0xff02,2,20,0,"AULA-F99 2.4G Dongle"));
        check(by.Reading(null) is {Name:"AULA F99",Online:false,ShowReceiver:true} &&
            WidgetState.From([InputIdentity.BuiltIn,by.Reading(null)],[]).Rows[1].Name == "AULA F99" &&
            !InputIdentity.IsF99("AULA F99 MAX Dongle"),
            "F99 无线接收器未唤醒时不被内置键盘遮挡，不混淆 MAX");
        var k = new HidPort("hid&mi_02",1,6,9,2,0);
        HidPort[] kb = [k,new("hid&mi_03",1,2,6,0,0),new("hid&mi_03",12,1,3,0,0),new("hid&mi_03",1,128,2,0,0)];
        HidPort[] ms = [new("hid&mi_00",1,2,8,0,0),new("hid&mi_01",1,6,9,0,0),
            new("hid&mi_02",0xff00,1,17,0,0),new("hid&mi_02",0xff01,1,0,0,41)];
        var separate = WidgetState.From([UsbProfiles.SharedInput("1915:1025","kb",kb)!,
            UsbProfiles.SharedInput("B6A4:4001","ms",ms)!],[]);
        check(separate.Rows is [{Id:"ms",Name:""},{Id:"kb",Name:""}] && separate.OnlineCount == 0 &&
            UsbProfiles.SharedInput("1915:1025","kb",[k]) == null &&
            UsbProfiles.SharedInput("1915:1025","kb",[k with {Product="AULA-F99"}])?.Name == "AULA F99" &&
            UsbProfiles.SharedInput("B6A4:4001","ms",kb) == null,
            "1915 与 B6A4 按公开接口区分键盘和鼠标，缺少身份时不假定 F99");

        var hs = new HidPort("hid&mi_02",0xffb5,1,8,8,0,"2.4G Wireless Receiver");
        HidPort[] combo = [k with {Path="hid&mi_00"},new("hid&mi_01",1,6,16,0,0),
            new("hid&mi_02",1,2,7,0,0),hs];
        var okr = Target("32C2:0018",combo);
        var acerMouse = Session(okr,q => [Hex("B5 01 01 38 35 09 14 38")]).Single();
        var acerKeyboard = new BatteryDevice("kb","",DeviceKind.Keyboard,null,Connection.Dongle);
        check(UsbProfiles.HasKeyboardReceiver(combo) &&
            WidgetState.From([InputIdentity.BuiltIn,acerKeyboard,acerMouse],[]).Rows is
                [{Percent:56},{Id:"kb",Percent:null,Online:false}] &&
            !UsbProfiles.HasKeyboardReceiver([..combo,hs with {Product="2.4G Mouse"}]) &&
            InputChecks.Usb("",InputFunctions.Mouse | InputFunctions.Keyboard,@"USB\VID_32C2&PID_0018\test")
                is {Kind:DeviceKind.Mouse, Online:false},
            "宏碁套装从另一接口补齐接收器名称，内置键盘不抢位，鼠标电量不复制给键盘");
        var g2 = UsbProfiles.G2Receiver("35BB:A209",
            new HidPort(@"HID\VID_35BB&PID_A209&MI_03\unit",0xff02,2,64,64,0))!;
        var air = new G2Battery.Discovery();
        const string audio = @"USB\VID_35BB&PID_A209&MI_00\unit";
        var audioOnly = new List<BatteryDevice>();
        G2Battery.AddAudioFallback(audioOnly,[audio,audio.ToLowerInvariant(),audio.Replace("A209","A009")]);
        var bothPorts = new List<BatteryDevice>{g2};
        G2Battery.AddAudioFallback(bothPorts,[audio]);
        check(audioOnly.Count == 1 && G2Battery.Eligible(audioOnly[0]) && !audioOnly[0].Online &&
            bothPorts.SequenceEqual([g2]) && !FeedbackReport.Build(audioOnly.ToArray(),[]).Contains("unit"),
            "G2 仅有 USB 音频接口时也能发现 A209，不重复计入 HID，不泄露设备路径");
        G2Battery.AddAudioFallback(bothPorts,[audio,audio+"2"]);
        check(bothPorts.Count(G2Battery.Eligible) == 2 && bothPorts.All(d=>!d.Online),
            "双 G2 接收器保留歧义，不把蓝牙读数分配给其中一台");
        check(G2Battery.Parse(Hex("00 0A 13 BB EC D0 00 01 3D B5")) == 61 &&
            G2Battery.Parse(Hex("BB EC D1 00 01 3D B6 CC EC D0 00 02 3D 01 C8")) == 61 &&
            G2Battery.Parse(Hex("BB EC D0 FF FF 3D B5")) == null,
            "G2 回放含前缀的公开 61% 通知，兼容合并通知和旧帧头，拒绝截断长度");
        var g2Panel = WidgetState.From([new("m","",DeviceKind.Mouse,31),new("k","",DeviceKind.Keyboard,63),
            audioOnly[0] with { Connection=Connection.Receiver,Percent=G2Battery.Parse(Hex("00 0A 13 BB EC D0 00 01 3D B5")) }],[]);
        check(g2Panel.Rows is [{Percent:31},{Percent:63},{Kind:DeviceKind.Earbuds,Percent:61,Online:true}],
            "G2 电量独立显示，不覆盖原有键鼠读数");
        var classic = HeadsetReader.ConnectedDevice(new HeadsetReader.Device
            {Address=4,Connected=1,Name="HECATE G2 Wireless 7.1"})!;
        var win = new BluetoothReadings();
        win.Observe("g2",@"BTHENUM\DEV_000000000004\test",null,"",74);
        var classicDevices = new List<BatteryDevice>{ classic };
        win.Apply(classicDevices);
        check(classicDevices.Single().Percent == 74 && !G2Battery.Eligible(classic),
            "G2 Wireless 7.1 按已连接设备地址读取 Windows 蓝牙电量，不向它发送 A209 命令");
        air.Observe(7,"EDIFIER BLE",false);
        air.Observe(7,"",true);
        check(G2Battery.Eligible(g2) && !G2Battery.Eligible(g2 with {Id=g2.Id.Replace("A209","A009")}) &&
            air.Single() == 7 && G2Battery.Query().SequenceEqual(Hex("AA EC D0 00 00 66")) &&
            G2Battery.Parse(Hex("BB EC D0 00 01 3D B5")) == 61 &&
            G2Battery.Parse(Hex("BB EC D0 00 01 00 78")) == 0,
            "HECATE G2 A209 蓝牙控制服务回放公开 61% 报文，零值有效，排除 A009");
        air.Observe(8,"EDIFIER BLE",true);
        check(air.Single() == null &&
            new[] {"BB EC D0 00 01 3D B4","BB EC D0 00 01 65 DD","BB EC D0 00 02 3D B6",
                "BB EC D1 00 01 3D B6","AA EC D0 00 00 66","BB EC D0"}.All(s => G2Battery.Parse(Hex(s)) == null),
            "多个漫步者广播不选设备，拒绝坏校验、越界、错命令、短包和回显");
        var trace = FeedbackReport.Build([g2],["35BB:A209  G2Ble  Earbuds 61%","35BB:A209  G2Ble  读取中 / pending",
            "35BB:A209  G2Ble  AA:BB:CC:DD:EE:FF"]);
        check(trace.Contains("G2Ble  Earbuds 61%") && trace.Contains("读取中 / pending") &&
            !trace.Contains("AA:BB") && !trace.Contains("unit"),
            "G2 反馈仅显示协议结果，不含蓝牙地址和设备路径");
    }
}
