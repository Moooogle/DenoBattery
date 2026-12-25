using DenoBattery;
using System.Runtime.InteropServices;

static partial class UsbChecks
{
    static void ReceiverDecemberChecks(Action<bool,string> check)
    {
        HidPort P(int mi,int page,int usage,int input,int output=0,int feature=0,string name="") =>
            new($"hid&mi_{mi:X2}&col_{page:X4}_{usage:X4}",page,usage,input,output,feature,name);
        var control = P(1,0xffb2,1,64,64,0,"Inphic IN9 SLE");
        HidPort[] mousePorts = [P(1,1,2,7),P(0,1,6,9),P(1,12,1,3),P(1,1,128,2),
            P(1,0xffb1,1,0,13),P(1,0xffb3,1,10,10),control];
        var mouse = Target("7768:642C",mousePorts);
        var feed = new ReceiverNotifications(mouse.Profile.Protocol);
        var heartbeat = Packet(64,Hex("06 FA 03 00 00 03 5A 00"));
        check(mouse.Passive && mouse.Reading(null) is {Name:"Inphic",Percent:null,ShowReceiver:true} &&
            feed.Take(0) == null && feed.Observe(heartbeat,30_000) && feed.Take(30_150) == 90 &&
            feed.Take(31_000) == null && !feed.Observe(heartbeat,60_000) && feed.Take(60_001) == 90 &&
            !feed.Observe(heartbeat,90_000) && feed.Take(180_000) == null,
            "英菲克星闪接收器跨扫描监听，30 秒心跳只消费一次，过期不续命");
        check(!feed.Observe(heartbeat[..8],0) &&
            !feed.Observe(Packet(64,6,250,3,0,0,3,0),0) && !feed.Observe(Packet(64,6,250,3,0,0,3,101),0) &&
            !feed.Observe(Packet(64,6,250,3,0,0,3,80,2),0) &&
            !feed.Observe(Packet(64,6,250,4,0,0,3,80),0) && feed.Take(0) == null &&
            UsbProfiles.Match(mouse.Code,[..mousePorts,control]) == null &&
            UsbProfiles.Match(mouse.Code,[..mousePorts[..^1],control with {Output=63}]) == null &&
            Target(mouse.Code,[..mousePorts[..^1],control with {Product="Other"}]).Profile.Model == "",
            "星闪接收器不推断具体型号，拒绝错误命令、过渡零、短包及歧义接口");

        var padControl = P(1,0xff,3,64,64,0,"BTP-KP70C XINPUT DONGLE");
        HidPort[] siblings = [P(1,1,6,27,2),P(1,1,2,6)];
        var kp = Target("20BC:5174",[padControl,..siblings]);
        var other = Gamepads.Decode(0,0,new(){Type=1})!;
        var wireless = Gamepads.Decode(1,0,new(){Type=1})! with {Name="BETOP KP70",Connection=Connection.Device};
        var bound = kp with {InputId=Gamepads.ReceiverSlot([other,wireless],1)};
        var query = Packet(64,2,21);
        check(Marshal.SizeOf<Gamepads.Capabilities>() == 32 && bound.InputId == "xinput:2" &&
            Gamepads.ReceiverSlot([other],1) == null && Gamepads.ReceiverSlot([wireless],2) == null &&
            Gamepads.ReceiverSlot([wireless,wireless with {Id="xinput:3"}],1) == null &&
            Gamepads.ReceiverSlot([wireless with {Band=ChargeBand.Full}],1) == null &&
            Replay(kp) == null && UsbProfiles.Match(kp.Code,[padControl]) == null &&
            UsbProfiles.Match(kp.Code,[padControl with {Product="unknown"},..siblings]) == null &&
            UsbProfiles.Match(kp.Code,[padControl,padControl,..siblings]) == null,
            "北通只绑定唯一匹配的 XInput 手柄，未绑定、已有电量及多个接收器不查询");
        var full = Packet(64,Hex("02 15 64 00 51 01 01"));
        var normal = Packet(64,Hex("02 15 5A 00 50 01 00 F0 0F"));
        check(Replay(bound,(query,normal)) == 90 && Replay(bound,(query,full)) == 100 &&
            Replay(bound,(query,query)) == null && Replay(bound,(query,full[..8])) == null &&
            Replay(bound,(query,Packet(64,2,21,101,0,80))) == null &&
            Replay(bound,(query,Packet(64,2,21,86,0,1))) == null,
            "北通 02 15 家族报文回放，拒绝回显、截断、越界和非状态帧");
        var f = new DeviceReader.BatteryCaps {Report=2,Bits=8,Count=1};
        check(DeviceReader.UniqueByteReport([f],2,64) && DeviceReader.UniqueByteReport([f with {Count=63}],2,64) &&
            !DeviceReader.UniqueByteReport([f,f with {Report=1}],2,64) &&
            !DeviceReader.UniqueByteReport([f],6,64) && !DeviceReader.UniqueByteReport([f with {Count=8}],2,64) &&
            !DeviceReader.UniqueByteReport([f with {Alias=1}],2,64) && !DeviceReader.UniqueByteReport([f],2,63),
            "HID 数组只在唯一报告号和已知长度下允许 Windows 单值表示");

        var by = P(1,0xff02,2,20,20,0,"2.4") with {B98Receiver=true};
        var kb = Target("3554:FA09",by,P(1,0xff04,2,0,0,8));
        var push = new ReceiverNotifications(kb.Profile.Protocol);
        byte[] Status(byte value,byte flags,byte type=5)
        {
            var frame = Packet(20,19,10,1,0,4,type,value,flags);
            frame[19] = (byte)frame.Sum(b=>(int)b);
            return frame;
        }
        var bad = Status(98,0); bad[19]++;
        check(kb.Passive && !Target(kb.Code,by with {B98Receiver=false},P(1,0xff04,2,0,0,8)).Passive &&
            UsbProfiles.Match(kb.Code,[by,by]) == null && !push.Observe(Status(50,16),1) &&
            push.Observe(Status(97,16),2) && !push.Observe(Status(50,0),2102) &&
            !push.Observe(Status(1,0,2),2103) && !push.Observe(bad,2104) && push.Take(2105)==97 &&
            push.Observe(Status(100,1),2200) && push.Take(2201)==100,
            "B98 仅监听匹配固件，拒绝插线假 50%、休眠帧与坏校验，保留同编号原查询");
        var rows = WidgetState.From([mouse.Reading(90),kb.Reading(97),other,
            bound.Reading(Replay(bound,(query,normal)))],[]).Rows;
        check(rows is [{Percent:90},{Percent:97},{Percent:null,Connection:Connection.Wired},{Percent:90,Id:"xinput:2"}] &&
            UiText.For(Language.Chinese).Description(rows[3]).Contains("90%"),
            "键鼠与两只手柄同屏，保留有线手柄，接收器百分比只显示在所绑定的手柄上");

        var report = FeedbackReport.Build(rows,["20BC:5174  BetopKp70C  Gamepad 90%","20BC:5174  BetopKp70C  Gamepad 90% private"]);
        check(report.Contains("BetopKp70C  Gamepad 90%") && !report.Contains("private") && !report.Contains("xinput:"),
            "手柄电量诊断仅保留固定格式的协议与数值，不上传槽位或自由文本");

        var boot = P(0,1,6,9,2);
        var multi = P(1,1,6,8);
        HidPort[] shared = [boot,P(1,1,2,8),P(1,0xff01,0,8),P(1,0xff02,2,0,0,8),
            P(1,12,1,3),P(1,1,128,2),multi,multi,multi];
        var keyboard = UsbProfiles.SharedInput("25A7:FA70","usb:k",shared);
        var b5 = P(1,0xffb5,1,8,8,0,"UGREEN Receiver");
        HidPort[] layout = [boot,P(1,1,2,7),P(2,1,6,16),P(2,1,128,2),P(2,12,1,3)];
        var ugreen = DeviceReader.UgreenTarget("usb:m",[..layout,b5])!;
        foreach (var product in new[]{"UGREEN Keyboard","UGREEN-K552"})
        {
            HidPort[] conflict = [boot with {Product=product},..layout[1..],b5];
            check(UsbProfiles.SharedInput("2B89:0043","usb:k",conflict)==null &&
                DeviceReader.UgreenTarget("usb:k",conflict)==null,
                product+" 与泛称接收器的身份冲突，不按鼠标发送厂商命令");
        }
        var request = Packet(8,0xb5,1);
        var link = new ProbeObservation();
        var rejected = Session(ugreen,_=>[Packet(8,0xb5,0x67,1,88)],observation:link);
        check(!rejected.Single().HasReading && link.Evidence.Reply==ProbeReply.LinkOnly &&
            Session(ugreen,_=>[Packet(8,0xb5,5,1,88),Packet(8,0xb5,1,1,73)],observation:link).Single().Percent==73 &&
            link.Evidence.Reply==ProbeReply.Matched,
            "绿联链路帧单独标记，不中断后续有效应答，也不把链路字节当读数");
        check(keyboard is {Kind:DeviceKind.Keyboard,Name:"",ShowReceiver:true,Percent:null} &&
            UsbProfiles.SharedInput("25A7:FA70","usb:k",shared[..^1]) == null &&
            UsbProfiles.Match("25A7:FA70",shared) == null &&
            DeviceReader.UgreenTarget("usb:m",[..layout,b5 with {Product="other"}]) == null &&
            DeviceReader.UgreenTarget("usb:m",[..layout,b5,b5]) == null &&
            WidgetState.From([keyboard,ugreen.Reading(null),other],[]).Rows is
                [{Kind:DeviceKind.Mouse,Percent:null,ShowReceiver:true},{Kind:DeviceKind.Keyboard,Percent:null},{Kind:DeviceKind.Gamepad}],
            "九集合共享键盘与六集合鼠标分别识别，未知厂商或重复控制接口不发送请求");
        check(Replay(ugreen,(request,Packet(8,0xb5,1,1,88))) == 88 &&
            Replay(ugreen,(request,Packet(8,0xb5,5,1,88))) == null &&
            Replay(ugreen,(request,Packet(8,0xb5,103,1,88))) == null &&
            Replay(ugreen,(request,Packet(8,0xb5,1,1,216))) == null,
            "绿联 HS6209 协议构造帧只收有效百分比，连接状态和高位值都不充当电量");
    }
}
