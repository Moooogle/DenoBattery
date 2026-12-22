using DenoBattery;

static partial class UsbChecks
{
    static void ReceiverLayoutChecks(Action<bool,string> check)
    {
        var both = InputFunctions.Mouse | InputFunctions.Keyboard;
        var f9 = new HidPort("hid&mi_02",0xff0f,1,32,16,0);
        var mouse = Target("32C2:0027",f9);
        var query = Packet(16,0x0e,0x20);
        byte[] Reply(string hex) => Packet(32,Hex(hex));
        var full = Reply("0E 20 03 13 20 07 10 00 64 8C");
        var charging = Reply("0E 20 03 13 20 07 10 00 E4 8C");
        var offline = Reply("0E 20 03 13 20 07 10 00 E4 0C");
        var transient = Reply("0E 20 03 13 20 07 10 00 00 80");
        check(Replay(mouse,(query,full)) == 100 && Replay(mouse,(query,charging)) == 100 &&
            Replay(mouse,(query,offline)) == null && Replay(mouse,(query,transient)) == null &&
            Session(mouse,_=>[Reply("0E 60 03 13 20 07 10 00 33 8C"),full]).Single().Percent == 100,
            "HS6219 公开电量和充电帧，忽略离线、瞬态零及其他推送");
        var g87 = InputChecks.Usb("",both,@"USB\VID_41E4&PID_2201\unit")!;
        var combination = WidgetState.From([mouse.Reading(null),g87,InputIdentity.BuiltIn],[]);
        check(combination.Rows is [{Name:"",Percent:null,ShowReceiver:true},{Name:"MCHOSE G87"}] &&
            UsbProfiles.Match(mouse.Code,[f9 with {Input=16}]) == null &&
            UsbProfiles.Match(mouse.Code,[f9,f9]) == null && UsbProfiles.Match(mouse.Code,[f9 with {Path="mi_00"}]) == null,
            "同机 G87 与共享鼠标接收器分行，未确认品牌或电量时只显示接收器");

        var feature = new HidPort("hid&mi_01",0xff00,1,0,0,33,"Wireless-Receiver");
        var companion = Port(0x8c,6,65);
        var lb = Target("088D:052F",feature,companion);
        var field = new DeviceReader.BatteryCaps {Report=15,Bits=8,Count=32};
        check(DeviceReader.LingbaoField(field) && !DeviceReader.LingbaoField(field with {Report=12}) &&
            !DeviceReader.LingbaoField(field with {Count=31}) && UsbProfiles.Match(lb.Code,[feature]) == null &&
            UsbProfiles.Match(lb.Code,[feature,companion,feature with {Feature=7}]) == null &&
            UsbProfiles.Match(lb.Code,[feature with {Product="Other"},companion]) == null &&
            DeviceReader.CanPoll(lb,0) && !DeviceReader.CanPoll(lb,59999) && DeviceReader.CanPoll(lb,60000),
            "M536 仅接受唯一 Feature 0F、32 字节数据和精确接收器，限制刷新频率");
        var sample = Hex("0F 00 30 02 EC 01 10 4D 35 33 36 01 06 4C 58 11 11 01 41 00 FF 00 FF D0 00 0C 31 BE 00 5B 81 2C C8");
        var old = sample.ToArray(); old[4] = 0xeb;
        BatteryDevice Read(byte[] reply)
        {
            int reads = 0;
            return DeviceReader.LingbaoSample(lb,()=>reads++ == 0 ? old : reply,
                q=>q.SequenceEqual(Packet(33,15,1,0x30,0,1,1)));
        }
        var active = sample.ToArray(); active[3]=0; active[21]=1;
        var fakeFull = active.ToArray(); fakeFull[18]=100; fakeFull[19]=1;
        var wrong = active.ToArray(); wrong[7]=0;
        check(Read(sample) is {Percent:65,Online:false,Age:ReadingAge.Historical} &&
            Read(active) is {Percent:65,Online:true} && Read(fakeFull).Percent == null &&
            Read(wrong).Percent == null && Read(sample[..32]).Percent == null &&
            DeviceReader.LingbaoSample(lb,()=>wrong,_=>throw new Exception("unknown receiver")).Percent == null,
            "M536 公开 65% 陈旧帧只显示上次读数，模拟活动帧可用，充电占位和错误型号不产生电量");

        var keyboard = Port(0xff60,0x61,33);
        var sibling = new HidPort("hid&mi_04",0xff59,0x61,65,65,0);
        var aula = Target("0C45:FEFE",keyboard with {Product="MINI 60 HE Pro Dongle"},sibling);
        var hfd = Packet(33,0,0xaa,0x10,0x18);
        var info = Packet(33,0,0x55,0x10,0x18); info[26]=76;
        var stale = info.ToArray(); stale[4]=0x18;
        check(Replay(aula,(hfd,info)) == 76 && Replay(aula,(hfd,stale)) == null &&
            UsbProfiles.Match(aula.Code,[sibling]) == null &&
            Target(aula.Code,keyboard,sibling).Profile.Protocol == BatteryProtocol.Sonix &&
            WidgetState.From([aula.Reading(null),InputIdentity.BuiltIn],[]).Rows[1].ShowReceiver,
            "FEFE 按产品串选择状态页，跳过 FF59 和旧页，接收器不被内置键盘遮挡");
        var x87 = Target(aula.Code,keyboard with {Product="2.4G Dongle"},sibling);
        var ajazz = Target(aula.Code,keyboard with {Product="AJAZZ AK980 PRO 2.4G"});
        var status = Packet(33,0,0x20,1); status[32]=0x21;
        var sonix = status.ToArray(); sonix[4]=62; sonix[32]+=62;
        var ping = hfd.ToArray(); ping[7]=1;
        Hex("02 00 05 00 02").CopyTo(info,21);
        check(Replay(x87,(ping,info)) == 76 && Replay(x87,(ping,null),(status,sonix)) == 62 &&
            Replay(ajazz,(status,sonix)) == 62 && Replay(ajazz,(status,null),(hfd,info)) == null &&
            Replay(Target(aula.Code,keyboard),(status,sonix)) == 62,
            "X87 验证身份后取电量，AK980 优先原有查询，普通 SONiX 仍独立工作");

        HidPort[] usb = [new("keys",1,6,9,2,65),new("macro",1,6,16,0,0),new("mouse",1,2,8,0,0),
            Port(0xff00,1,0,520),Port(0xff00,1,0,6),new("aux",0xff00,1,4,0,0)];
        HidPort[] vgn = [new("hid&mi_00",1,2,8,0,0),new("hid&mi_01",0xff04,1,21,21,0),
            new("hid&mi_01",0xff00,1,0,0,1032),new("hid&mi_01",0xff00,1,0,0,6),Port(0xff60,0x61,64)];
        var vgnReceiver = UsbProfiles.SharedInput("391D:1A37","usb:mouse",vgn)!;
        check(WidgetState.From([vgnReceiver,aula.Reading(null),InputIdentity.BuiltIn],[]).Rows is
            [{Kind:DeviceKind.Mouse,Name:"",Online:false},{Kind:DeviceKind.Keyboard,ShowReceiver:true}] &&
            UsbProfiles.Match("391D:1A37",vgn) == null &&
            UsbProfiles.SharedInput("391D:1A37","usb:mouse",vgn[1..]) == null,
            "VGN 21 字节控制接口只显示接收器，独立键盘保留，不向其他 64 字节接口发送查询");
        const string apple = "05AC:024F";
        check(UsbProfiles.Match(apple,usb) == null && UsbProfiles.KeyboardReceiver(apple,usb) is
            {Kind:DeviceKind.Keyboard,Connection:Connection.Usb,Percent:null,Name:""} &&
            UsbProfiles.KeyboardReceiver(apple,[..usb,keyboard]) == null &&
            UsbProfiles.KeyboardReceiver(apple,[..usb,usb[3]]) == null &&
            Replay(Target(apple,keyboard),(status,sonix)) == 62,
            "024F 的 520/6 字节布局只标识键盘，不干扰同编号无线协议");
        HidPort[] s98 = [new("hid&mi_02",0xff01,1,65,65,0),new("hid&mi_01",0xff01,0xff01,4,0,0),
            new("hid&mi_00",1,6,65,2,0),new("hid&mi_01",1,6,64,0,0),
            new("hid&mi_01",12,1,3,0,0),new("hid&mi_01",1,128,2,0,0)];
        check(UsbProfiles.SharedInput("1A2C:7FFF","usb:test",s98) is
            {Connection:Connection.Receiver,ShowReceiver:true,Kind:DeviceKind.Keyboard,Online:false,Percent:null,Name:""} &&
            UsbProfiles.SharedInput("1A2C:7FFF","usb:test",s98[1..]) == null &&
            UsbProfiles.Match("1A2C:7FFF",s98) == null &&
            HeadsetReader.ConnectedDevice(new(){Address=1,Name="AULA S98",Connected=1})?.Kind == DeviceKind.Keyboard,
            "S98 同布局只显示无线接收器，缺集合不猜，蓝牙按键盘识别");
    }
}
