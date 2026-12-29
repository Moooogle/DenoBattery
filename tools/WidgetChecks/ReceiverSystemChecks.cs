using DenoBattery;

static partial class UsbChecks
{
    static void ReceiverSystemChecks(Action<bool,string> check)
    {
        var relative = new DeviceReader.BatteryCaps { Page=0x85,Usage=0x64,Bits=8,Count=1,Absolute=1,Max=100 };
        var remaining = relative with {Usage=0x66,Max=255,Report=6,Link=2};
        var mode = remaining with {Usage=0x2c,Bits=2,Max=3};
        check(remaining.HasMode(mode) && !remaining.HasMode(mode with {Link=1}) &&
            !remaining.HasMode(mode with {Report=5}) && !remaining.HasMode(mode with {Count=2}) &&
            !remaining.HasMode(mode with {Range=1}) && !remaining.HasMode(mode with {Bits=1}) &&
            !remaining.HasMode(mode with {Max=1}) && !remaining.HasMode(mode with {Usage=0x2d}),
            "剩余容量必须有同一报告和同一集合的独立容量模式字段");
        check(Enumerable.Range(0,101).All(n=>remaining.Percent((uint)n,2)==n) &&
            Enumerable.Range(101,155).All(n=>remaining.Percent((uint)n,2)==null) &&
            (remaining with {Max=100}).Percent(56,2)==56 && remaining.Percent(128)==null,
            "百分比容量按原值显示，原始 100 不误算为 39%，128 不误算为 50%");
        check(new uint?[]{null,0,1,3,4,255}.All(m=>remaining.Percent(56,m)==null &&
            (remaining with {Max=100}).Percent(56,m)==null),
            "毫安时、毫瓦时、布尔状态、未知或缺失单位不转换为百分比");
        check(relative.Percent(0)==0 && relative.Percent(73)==73 && relative.Percent(101)==null &&
            (relative with {Max=255}).Percent(128)==null && (relative with {Usage=0x65}).Percent(87)==null &&
            (relative with {Count=2}).Percent(25)==null, "标准 HID 相对电量只接受明确的 0–100 单值，不缩放未知值");

        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var bluetooth = new BluetoothReadings();
        bluetooth.Observe("bluetooth:"+a,"bluetooth-node",DeviceKind.Keyboard,"",null);
        check(bluetooth.HasContainer(a) && !bluetooth.HasContainer(b),
            "蓝牙接口即使还没有电量行，也排除该容器作为 USB 接收器的电量来源");
        int? Level(object? value) => DeviceReader.ContainerLevel(a,a.ToString("B"),true,value);
        int? Combined(object? value,object? life=null) =>
            DeviceReader.ContainerLevel(a,a.ToString("B"),true,life,value);
        check(Enumerable.Range(0,101).All(n => Combined((byte)n)==n) &&
            Enumerable.Range(101,100).All(n => Combined((byte)n)==n-100) &&
            Enumerable.Range(201,55).All(n => Combined((byte)n)==null),
            "BatteryPlusCharging 全 256 字节边界回放，区分直读、充电和未知状态");
        check(Combined((byte)178,(byte)0)==0 && Combined((byte)178,(byte)101)==78 &&
            Combined((byte)178,(byte)255)==78 && Combined(null)==null && Combined(178)==null &&
            Combined("178")==null && DeviceReader.ContainerLevel(a,b.ToString(),true,null,(byte)178)==null &&
            DeviceReader.ContainerLevel(a,a.ToString(),false,null,(byte)178)==null,
            "优先保留 BatteryLife 的零值，组合字段只补读同一在线容器的字节值");
        check(Level((byte)0)==0 && Level((byte)100)==100 && Level((byte)101)==null && Level((byte)255)==null &&
            Level("92")==null && Level(null)==null && Level(92)==null &&
            DeviceReader.ContainerLevel(a,b.ToString(),true,(byte)92)==null &&
            DeviceReader.ContainerLevel(a,a.ToString(),false,(byte)92)==null &&
            DeviceReader.ContainerLevel(Guid.Empty,Guid.Empty.ToString(),true,(byte)92)==null,
            "Windows 设备属性区分真实零、未知状态、已断开、类型错误和错配容器");

        const string kb = @"USB\VID_25A7&PID_FA70\one";
        const string mouse = @"USB\VID_2B89&PID_0043\two";
        const string s98 = @"USB\VID_1A2C&PID_7FFF\three";
        const string shared = @"USB\VID_0C45&PID_FEFE\four";
        const string page = @"HID#VID_0C45&PID_FEFE&MI_03#four";
        HidPort[] SharedLayout(string product,string sibling,int mouseLength=6)
        {
            HidPort[] ports = [
                new(page,0xff60,0x61,33,33,0,product),
                new("hid&mi_04",0xff59,0x61,65,65,0,sibling),
                new("hid&mi_02",0xffff,1,4,0,0),new("hid&mi_00",1,6,9,2,0),
                new("hid&mi_01",1,2,mouseLength,0,0),new("hid&mi_02",12,1,3,0,0),
                new("hid&mi_02",1,128,2,0,0),new("hid&mi_02",1,6,16,0,0),new("hid&mi_02",1,14,9,0,0)];
            return ports;
        }
        UsbTarget SharedKeyboard(string product,string sibling,int mouseLength=6) =>
            Target("0C45:FEFE",SharedLayout(product,sibling,mouseLength));
        var smart = SharedKeyboard("SMART875","SMART875");
        var mini = SharedKeyboard("MINI 68 HE PRO Dongle","MINI 68 HE PRO Dongle");
        foreach (var (product,name) in new[]{("YUNZII B98 PRO 2.4G","YUNZII B98 PRO"),("ERA75 2.4G WIRELESS","ERA75")})
        {
            var target = SharedKeyboard(product,product);
            var row = target.Reading(null);
            check(row.Name == name && row.Kind == DeviceKind.Keyboard && row.ShowReceiver && !row.HasReading &&
                target.Profile.Protocol == BatteryProtocol.Sonix &&
                FeedbackReport.Build([row],[]).Contains("model="+name) &&
                SharedKeyboard(product,"different").Reading(null).Name == "" &&
                SharedKeyboard(product,product,7).Reading(null).Name == "" &&
                SharedKeyboard(product+"-serial",product+"-serial").Reading(null).Name == "",
                name+" 核对九个集合和双接口产品名，仅识别键盘，不推断电量或增加命令");
        }
        const string ganssName = "GS3101T-PRO 2.4G";
        var ganss = SharedKeyboard(ganssName,ganssName);
        var first = Packet(33,0,0xaa,16,24);
        var second = Packet(33,0,0xaa,16,24,24,0,0,1);
        byte[] Info(byte pid=9,byte mode=2,byte level=45)
        {
            var frame=Packet(33,0,0x55,16,24);
            frame[13]=0x45; frame[14]=12; frame[15]=pid; frame[16]=0x80;
            frame[25]=mode; frame[26]=level;
            return frame;
        }
        var end = Packet(33,0,0x55,16,24,24,0,0,1);
        const string tname="Langtu T87-2.4G";
        var t87=SharedKeyboard(tname,tname);
        check(t87.Profile.Protocol==BatteryProtocol.HfdKeyboard && t87.Reading(null).Name=="Langtu T87" &&
            Replay(t87,(first,Info(6,2,64)),(second,end))==64 &&
            FeedbackReport.Build([t87.Reading(64)],[]).Contains("model=Langtu T87"),
            "狼途 T87 按原厂顺序读取两页，模拟配对型号、无线模式和电量");
        check(UsbProfiles.Match("0C45:FEFE",SharedLayout(tname,"other"))==null &&
            UsbProfiles.Match("0C45:FEFE",SharedLayout(tname,tname,7))==null &&
            UsbProfiles.Match("0C45:FEFE",SharedLayout(tname,tname)[..8])==null &&
            Replay(t87,(first,Info()))==null && Replay(t87,(first,Info(6,1)))==null &&
            Replay(t87,(first,Info(6,2,0)))==null && Replay(t87,(first,Info(6,2,101)))==null &&
            Replay(t87,(first,Info(6)),(second,null))==null && Replay(t87,(first,Info(6)),(second,Info(6)))==null,
            "狼途 T87 排除缺集合、异名、错配、错模式、无效值和缺失或重复尾页");
        check(ganss.Profile.Protocol == BatteryProtocol.HfdKeyboard && ganss.Port.Interface(3) &&
            FeedbackReport.Build([ganss.Reading(null)],[]).Contains("model=GS3101T-PRO") &&
            SharedKeyboard(ganssName,"other").Profile.Protocol == BatteryProtocol.Sonix &&
            SharedKeyboard(ganssName,ganssName,7).Profile.Protocol == BatteryProtocol.Sonix &&
            Replay(ganss,(first,Info()),(second,end))==45,
            "GS3101T-PRO 双接口同名及九集合匹配后仅从 FF60 读取双页模拟设备信息");
        check(Replay(ganss,(first,Info(0x44)))==null && Replay(ganss,(first,Info(mode:1)))==null &&
            Replay(ganss,(first,Info(level:101)))==null && Replay(ganss,(first,Info(level:0)))==null &&
            Replay(ganss,(first,Info()),(second,null))==null && Replay(ganss,(first,Info()),(second,Info()))==null,
            "GS3101T-PRO 拒绝其他型号、有线模式、空值、越界、重复页和缺页");
        check(smart.Profile.Protocol == BatteryProtocol.Sonix && smart.Reading(null).Name=="SMART875" &&
            mini.Profile.Protocol == BatteryProtocol.Sonix && mini.Reading(null).Name=="MINI 68 HE PRO" &&
            SharedKeyboard("SMART875","different").Reading(null).Name=="" &&
            SharedKeyboard("2.4G Wireless Receiver","2.4G Wireless Receiver").Reading(null).Name=="" &&
            FeedbackReport.Build([mini.Reading(null)],[]).Contains("model=MINI 68 HE PRO"),
            "相同九集合只按一致的产品名识别 SMART875 和 MINI 68，匿名或冲突设备不猜型号、不换协议");
        DeviceReader.ReceiverSource Key(string parent) => new(parent,"usb:"+parent,DeviceKind.Keyboard);
        var m = new DeviceReader.ReceiverSource(mouse,"usb:"+mouse,DeviceKind.Mouse);
        var f = new DeviceReader.ReceiverSource(shared,page,DeviceKind.Keyboard);
        BatteryDevice Row(DeviceReader.ReceiverSource source) =>
            new(source.Id,"",source.Kind,null,Connection.Receiver,ShowReceiver:true);
        int reads = 0;
        var trace = new List<string>();
        Task<int?> Read(Guid id) { reads++; return Task.FromResult<int?>(id==a ? 63 : 82); }
        void Fill(List<BatteryDevice> rows,List<DeviceReader.ReceiverSource> sources,Func<string,Guid> lookup,
            Func<Guid,Task<int?>>? read = null) =>
            DeviceReader.FillReceiverLevels(rows,sources,lookup,(_,id)=>(read ?? Read)(id),trace.Add).GetAwaiter().GetResult();

        List<BatteryDevice> pair = [Row(Key(kb)),InputIdentity.BuiltIn,Row(m)];
        Fill(pair,[m,Key(kb)],p=>p==kb ? a : b);
        var report = FeedbackReport.Build(pair.ToArray(),trace.ToArray());
        check(reads==2 && WidgetState.From(pair.ToArray(),[]).Rows is
            [{Kind:DeviceKind.Mouse,Percent:82,ShowReceiver:false},{Kind:DeviceKind.Keyboard,Percent:63,ShowReceiver:false}] &&
            report.Contains("25A7:FA70  WindowsBattery  Keyboard 63%") && !report.Contains(a.ToString()) &&
            !report.Contains("PID_FA70"), "六集合鼠标和九集合键盘分别取模拟系统电量，诊断不包含设备实例或容器");
        Fill(pair,[m,Key(kb)],p=>p==kb ? a : b);
        check(reads==2,"现有读数优先，不再读取系统属性");
        List<BatteryDevice> conflict = [Row(Key(s98)),Row(m)];
        Fill(conflict,[Key(s98),m],_=>a);
        conflict.Add(new("bluetooth:"+a,"AULA S98",DeviceKind.Keyboard,41,Connection.Bluetooth));
        Fill(conflict,[Key(s98)],_=>a);
        check(reads==2 && conflict.Take(2).All(d=>d.Percent==null),
            "共用容器和已关联的蓝牙容器不得充当接收器电量");
        List<BatteryDevice> changed = [Row(f),Row(Key(s98))];
        int identity = 0;
        Fill(changed,[f],_=>identity++==0 ? a : b);
        Fill(changed,[Key(s98)],_=>b,_=>Task.FromException<int?>(new TimeoutException()));
        Fill(changed,[Key(s98)],_=>b,_=>Task.FromResult<int?>(101));
        check(changed.All(d=>d.Percent==null && d.ShowReceiver),
            "读取中换接收器、超时和未知值都保留连接行，不生成百分比");
        Fill(changed,[Key(s98)],_=>b,_=>Task.FromException<int?>(new UnauthorizedAccessException("private-name")));
        var evidence = FeedbackReport.Build(changed.ToArray(),trace.ToArray());
        check(new[] {"Changed","Timeout","NoValue","AccessDenied","Ambiguous"}.All(reason=>evidence.Contains("issue="+reason)) &&
            !evidence.Contains("private-name") && !evidence.Contains(b.ToString()),
            "系统读取失败区分设备变化、超时、未知值、拒绝访问和容器冲突，丢弃异常原文与容器标识");
        Fill(changed,[f,Key(s98)],p=>p==s98 ? b : a);
        check(changed is [{Percent:63,Name:""},{Percent:82,Name:""}],
            "共享 FEFE 控制接口和 7FFF 键盘按各自物理父设备匹配模拟系统电量，不推断具体型号");
        var hid = Key(s98) with {Ports=[new(@"HID#VID_1A2C&PID_7FFF&MI_00#fixture",1,6,65,2,0)]};
        List<BatteryDevice> hotplug = [Row(hid)];
        var active = a;
        void Fallback(Func<HidPort,DeviceReader.HidBattery?> sample) =>
            DeviceReader.FillReceiverLevels(hotplug,[hid],_=>active,(_,_)=>Task.FromResult<int?>(null),
                trace.Add,sample).GetAwaiter().GetResult();
        Fallback(_=>{active=b;return new(s98,a,60,null);});
        check(hotplug[0].ShowReceiver && !hotplug[0].HasReading && trace.Last().Contains("Changed"),
            "补读接口期间更换同编号接收器，丢弃拔出前的读数");
        Fallback(_=>throw new UnauthorizedAccessException("sensitive-path"));
        var failure=FeedbackReport.Build(hotplug.ToArray(),trace.ToArray());
        check(!hotplug[0].HasReading && failure.Contains("WindowsHid  无有效读数 / no valid reply  reply=None bytes=0 issue=AccessDenied")
            && !failure.Contains("sensitive-path") && !failure.Contains("fixture"),
            "子设备属性被拒绝时只报告原因，不泄露路径或中断扫描");
    }
}
