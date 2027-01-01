using DenoBattery;

static partial class UsbChecks
{
    static void ReceiverScanChecks(Action<bool,string> check)
    {
        // These fixtures retain the collection sizes, not the user's instance
        // paths. Model names and success replies below are independent controls.
        const string green = "2B89:0043", vgn = "391D:1A37", compx = "25A7:FA70",
            glw = "3837:3033", mouse65 = "1D57:FA65", internalKb = "0B05:19B6",
            aula = "1A2C:7FFF", keyboard = "0C45:FEFE", hsMouse = "1EA7:0064", hsComposite = "1EA7:0066";
        const string vt3 = "24AE:1462", g7 = "0E6A:0110", logitech = "046D:C547";
        string Parent(string code) => @"USB\VID_" + code.Replace(":","&PID_") + @"\fixture";
        string Row(string code) => "usb:" + Parent(code);
        DeviceReader.ReceiverInventory Make(params string[] codes)
        {
            var inventory = new DeviceReader.ReceiverInventory([InputIdentity.BuiltIn]);
            foreach (var code in codes)
            {
                int index = 0;
                void Add(int mi,int page,int usage,int input,int output=0,int feature=0)
                {
                    var name = code switch
                    {
                        g7 => "AULA-G7", vt3 => "Rapoo Gaming Device",
                        green => "UGREEN Receiver", vgn => "Dragonfly F1 V2 Pro+",
                        glw => "MCHOSE G87 V2 2.4G", "5253:1021" => "MCHOSE A7 Pro",
                        compx => "2.4G Wireless Receiver", aula => "2.4G Wireless Device", _ => ""
                    };
                    string path = @"HID#VID_" + code.Replace(":","&PID_") + $"&MI_{mi:X2}&Col{++index:X2}#fixture";
                    var entry = (code,Parent(code),new HidPort(path,page,usage,input,output,feature,name));
                    (code is keyboard or hsMouse or hsComposite or mouse65 or vt3 or logitech ? inventory.Ports : inventory.Shared).Add(entry);
                }
                switch (code)
                {
                    case "1A2C:8FFF":
                        Add(0,0xff02,2,65,65); Add(1,1,6,9,2); Add(2,1,2,8);
                        Add(3,1,6,64); Add(3,1,6,64); Add(3,1,128,2); Add(3,12,1,3); Add(3,0xff01,0xff01,4);
                        break;
                    case "5253:1021":
                        Add(0,1,2,8); Add(1,1,6,11,2); Add(1,12,1,3);
                        Add(2,0xff0b,0x104,61,61,61); Add(2,0xff01,1,65,65,65);
                        break;
                    case glw:
                        Add(0,1,6,9,2); Add(1,1,0,65,65); Add(2,0xff31,0x74,65,65);
                        Add(3,0xff70,0x71,65,65); Add(4,12,1,3); Add(4,1,128,3);
                        Add(4,1,12,2); Add(4,1,6,16,2); Add(5,1,2,8);
                        break;
                    case mouse65:
                        Add(0,1,6,9); Add(1,1,2,8); Add(2,1,128,2); Add(2,12,1,3);
                        Add(2,10,0,5); Add(2,0xff00,1,64,64); Add(3,1,6,15);
                        break;
                    case internalKb:
                        Add(0,1,6,61,2); Add(0,0xff89,16,0,0,17); Add(0,1,2,5);
                        Add(1,0x59,1,0,0,51); Add(0,1,128,2); Add(0,0xff31,0x76,6,0,64);
                        Add(0,0xff82,0xcf,17,61,61); Add(0,0xff31,0x79,32,64,64);
                        Add(0,12,1,3); Add(0,1,12,2,2);
                        break;
                    case vt3:
                        Add(0,1,2,8); Add(1,1,6,9,2); Add(1,1,6,19); Add(1,12,1,3); Add(1,1,128,2);
                        Add(1,0xff00,14,33,33); Add(1,0xff00,15,0,0,33); Add(1,0xff00,16,0,0,33);
                        Add(1,0xff00,17,32,32); Add(1,0xff00,2,19,19); Add(1,0xff00,18,24,24);
                        Add(2,0xff00,1,513,513);
                        break;
                    case logitech:
                        Add(0,1,2,14); Add(1,1,6,17,2); Add(1,12,1,5); Add(1,1,128,2);
                        Add(2,0xff00,1,7,7); Add(2,0xff00,2,20,20);
                        break;
                    case "35BB:A009":
                        Add(3,12,1,3); Add(3,0xff02,2,64,64); Add(3,12,1,2,2,16);
                        var receiver = UsbProfiles.G2Receiver(code,inventory.Shared.Single(x=>x.Code==code && x.Port.Page==0xff02).Port)!;
                        inventory.Devices.Add(receiver);
                        inventory.Candidates[Row(code)] = receiver;
                        break;
                    case g7:
                        Add(3,0xff02,2,65,65); Add(4,12,1,16,16);
                        break;
                    case hsComposite:
                        Add(0,1,6,9,2); Add(1,1,2,7); Add(1,12,1,3); Add(1,1,128,2);
                        Add(1,0xffbc,0x88,2); Add(1,0xffb5,1,8,8);
                        break;
                    case hsMouse:
                        Add(1,0xffb5,1,8,8); Add(1,1,2,7);
                        break;
                    case green:
                        Add(0,1,6,9,2); Add(1,1,2,7); Add(1,0xffb5,1,8,8);
                        Add(2,1,6,16); Add(2,1,128,2); Add(2,12,1,3);
                        break;
                    case compx:
                        Add(0,1,6,9,2); Add(1,1,2,8); Add(1,0xff01,0,8); Add(1,0xff02,2,0,0,8);
                        Add(1,12,1,3); Add(1,1,128,2); for(int i=0;i<3;i++) Add(1,1,6,8);
                        break;
                    case aula:
                        Add(2,0xff01,1,65,65); Add(0,1,6,65,2); Add(1,1,128,2);
                        Add(1,12,1,3); Add(1,1,6,64); Add(1,0xff01,0xff01,4);
                        break;
                    case vgn:
                        Add(0,1,2,8); Add(1,0xff04,1,21,21); Add(1,0xff00,1,0,0,1032);
                        Add(1,0xff00,1,0,0,6); Add(1,0xff01,1,0,0,8); Add(1,0xff02,1,4);
                        Add(1,1,6,8,2); Add(1,1,128,2); Add(1,1,14,9); Add(1,1,6,21);
                        Add(1,12,1,3); Add(2,0xff60,97,64,64);
                        break;
                    case keyboard:
                        Add(0,1,6,9,2); Add(1,1,2,6); Add(2,1,6,16); Add(2,1,14,9);
                        Add(2,1,128,2); Add(2,12,1,3); Add(2,0xffff,1,4);
                        Add(3,0xff60,97,33,33); Add(4,0xff59,97,65,65);
                        break;
                }
            }
            return inventory;
        }
        // Public passive capture, ferloom/Wireless-Device-Battery-Monitor #890.
        var status07 = Hex("07 20 04 F0 0A F0 0A 01 64 00 03 01 00 62 46 01 02 02 BB");
        var calls = new List<BatteryProtocol>();
        byte[]? sharedFrame=null;
        var trace = new List<string>();
        var baseRead=Packet(65,0,0x55,4,0,56,56);
        var baseReply=Packet(65,0,0xaa,4,0,0,56,0,0,0,1,0,0,3,2,1);
        var profileRead=Packet(65,0,0x55,5,0,248,56,192);
        var profileReply=Packet(65,0,0xaa,5,0,0,56,192,0,0,1);
        profileReply[41]=0x80|37;
        var tailRead=Packet(65,0,0x55,5,0,0,8,248);
        var tailReply=Packet(65,0,0xaa,5,0,0,8,248);
        // Orrick-oss/BatteryMonitor protocol.rs capture. K99 payload is synthetic.
        var a7Frame=Hex("11 06 53 52 10 00 05 04 07 04 09 4C 00 4C 00 00 00 00 00 00 00");
        var a7Request=Packet(65,0x11,0xf9);
        Array.Fill(a7Request,(byte)255,2,19);
        var k99Read=Packet(65,0,0x55,5,0,56,56);
        byte[] K99(byte level)
        {
            var data=Packet(65,0,0xaa,5,0,0,56,0,0,0,1);
            data[41]=level; data[4]=(byte)(57+level);
            return data;
        }
        BatteryDevice[] Scan(DeviceReader.ReceiverInventory scan,int? standard=null,int? os=null,bool deferred=false,
            Func<string,int?>? osReading=null,Func<HidPort,string,Guid,DeviceReader.HidBattery?>? child=null,
            int? snapshotLevel=null)
        {
            calls.Clear(); trace.Clear();
            var ids = new Dictionary<string,Guid>();
            Guid Container(string parent) => ids.TryGetValue(parent,out var id) ? id : ids[parent]=Guid.NewGuid();
            Task<DeviceReader.PollResult> Poll(UsbTarget target)
            {
                calls.Add(target.Profile.Protocol);
                if (target.Profile.Protocol == BatteryProtocol.StandardHid)
                {
                    var value = target.StandardInput ? snapshotLevel ?? standard : standard;
                    return Task.FromResult(new DeviceReader.PollResult(value.HasValue ?
                        [new(target.InputId!,"",target.Profile.Kind,value)] : [],deferred,
                        deferred ? new(Issue:ProbeIssue.Cooldown) : value.HasValue ?
                            new(ProbeReply.Matched,(ushort)target.Port.Input) : new(Issue:ProbeIssue.ReadFailed)));
                }
                var probe = new ProbeObservation();
                if (target.Profile.Protocol == BatteryProtocol.HidPlus)
                {
                    Task<byte[]?> Reply(byte[]? q,Func<byte[],bool> accept,int timeout)
                    {
                        if (q is not [17,1,..] || q.Length!=20) throw new Exception("HID++ request");
                        var b=Packet(20,17,1,q[2],q[3]);
                        switch (q[2],q[3]>>4)
                        {
                            case (0,0): b[4]=(q[4]*256+q[5]) switch {5=>9,0x1004=>12,_=>0}; break;
                            case (9,2): b[4]=3; break;
                            case (12,0): b[5]=2; break;
                            case (12,1): b[4]=65; break;
                        }
                        return Task.FromResult(probe.Match(b,accept,target)?b:null);
                    }
                    return Task.FromResult(new DeviceReader.PollResult(
                        HidPlus.Read(target,Reply).GetAwaiter().GetResult(),Evidence:probe.Evidence));
                }
                var values = Session(target,q => target.Profile.Protocol switch
                {
                    BatteryProtocol.Semico when target.Passive && !target.Feature && q==null &&
                        target.Port.Interface(0) && target.Port.Is(0xff02,2) => sharedFrame==null ? [] : [sharedFrame],
                    BatteryProtocol.Rapoo when target.Code==vt3 && target.Passive && q==null => [status07],
                    BatteryProtocol.Fa65 when q==null => [Packet(5,3,0x10,0x40,1,63)],
                    BatteryProtocol.MchoseA7Pro when target.Feature && target.Port.Is(0xff01,1) &&
                        q!.SequenceEqual(a7Request) => [Packet(65,a7Frame)],
                    BatteryProtocol.GlwKeyboard when target.Port.Is(0xff31,0x74) &&
                        q!.SequenceEqual(k99Read) => [K99(36)],
                    BatteryProtocol.GlwKeyboard when q!.SequenceEqual(baseRead) => [baseReply],
                    BatteryProtocol.GlwKeyboard when q!.SequenceEqual(profileRead) => [profileReply],
                    BatteryProtocol.GlwKeyboard when q!.SequenceEqual(tailRead) => [tailReply],
                    BatteryProtocol.Hs6209 when target.Code==hsComposite && target.Port.Is(0xffb5,1) &&
                        target.Port.Interface(1) && q!.SequenceEqual(Packet(8,0xb5,1)) =>
                        [Packet(8,0xb5,5,0x94,4,0,1,8),Packet(8,0xb5,0x67),Packet(8,0xb5,1,1,56)],
                    BatteryProtocol.Hs6209 when target.Code==hsMouse && q!.SequenceEqual(Packet(8,0xb5,1)) => [Packet(8,0xb5,1,1,88)],
                    BatteryProtocol.DragonflyStatus when q![1]==0xfd => [Packet(21,8,0xfd,0,1,2,3,4,5,6,0,1,0,14,0xd6)],
                    BatteryProtocol.DragonflyStatus when q![1]==2 => [Packet(21,8,2,0,0,4,0,1,69,0,0xab)],
                    BatteryProtocol.Sonix => [Packet(33,0xde,0xad,0xbe,0xef)],
                    _ => throw new Exception("Unexpected USB query")
                },observation:probe);
                if (!values.Any(d=>d.HasReading)) probe.Fail(ProbeIssue.NoValue);
                return Task.FromResult(new DeviceReader.PollResult(values,Evidence:probe.Evidence));
            }
            DeviceReader.ReadReceivers(scan,Poll,Container,(parent,_)=>Task.FromResult(
                osReading==null ? os : osReading(parent)),trace.Add,child==null ? null : port => {
                    string parent=scan.Ports.Concat(scan.Shared).Single(x=>x.Port==port).Parent;
                    return child(port,parent,Container(parent));
                }).GetAwaiter().GetResult();
            return WidgetState.From(scan.Devices.ToArray(),[]).Rows;
        }

        const string sharedCode="1A2C:8FFF";
        var untyped=Make(sharedCode);
        var sharedPorts=untyped.Shared.Select(x=>x.Port).ToArray();
        var quietReceiver=Scan(untyped);
        check(calls.SequenceEqual([BatteryProtocol.Semico]) && quietReceiver[0] is {Kind:DeviceKind.SharedReceiver,Percent:null,Online:false} &&
            quietReceiver[1].Connection==Connection.BuiltIn && !CheckTarget.Options(0,quietReceiver,UiText.For(Language.English))
                .Any(x=>x.LocalId==Row(sharedCode)),"八集合接收器仅被动监听，不冒充键鼠或匹配验证对象");
        check(UsbProfiles.SharedInput(sharedCode,"id",sharedPorts[1..])==null &&
            UsbProfiles.SharedInput(sharedCode,"id",[sharedPorts[0] with {Input=64},..sharedPorts[1..]])==null &&
            UsbProfiles.SharedInput(sharedCode,"id",[sharedPorts[0],sharedPorts[1],sharedPorts[2],sharedPorts[4],..sharedPorts[4..]])==null,
            "共享接收器拒绝缺集合、重复路径和长度不符");
        check(Scan(Make(sharedCode),os:0)[0] is {Kind:DeviceKind.SharedReceiver,Percent:0} &&
            Scan(Make(sharedCode),child:(port,parent,id)=>port.Interface(0)?new(parent,id,73,null):null)[0].Percent==73,
            "共享接收器 Windows 零值与同父接口电量");
        // Public status prefixes, with synthetic zero padding (BrimDeck #613, Octans #255).
        sharedFrame=Packet(65,0,0xaa,0x55,0xcc,0x33,0x0e,66,1);
        check(Scan(Make(sharedCode))[1] is {Kind:DeviceKind.Keyboard,Percent:66},"共享接收器无线键盘状态页");
        sharedFrame=Packet(65,0,0xaa,0x55,0xcc,0x33,0xfd,81,1);
        var neutral=Scan(Make(sharedCode));
        check(neutral[0] is {Kind:DeviceKind.SharedReceiver,Percent:81,Online:false} &&
            WidgetState.From([..neutral,new("real","",DeviceKind.Mouse,54)],[]).Rows[0].Percent==54 &&
            FeedbackReport.Build(neutral,trace.ToArray()).Contains("empty Mouse"),
            "FD 报文有电量但归属未知，已知鼠标不被挤掉");
        var listen=new ReceiverNotifications(BatteryProtocol.Semico,sharedCode);
        var receiverTarget=new UsbTarget(sharedCode,new(BatteryProtocol.Semico,"",DeviceKind.SharedReceiver),sharedPorts[0]);
        check(listen.Observe(sharedFrame,0) && listen.Reading(receiverTarget,1,out _).Percent==81 &&
            listen.Reading(receiverTarget,10,out _).Age==ReadingAge.Recent &&
            listen.Reading(receiverTarget,15000,out _).Percent==null &&
            !ReceiverNotifications.SemicoLive(Alter(sharedFrame,6,0)) && !ReceiverNotifications.SemicoLive(Alter(sharedFrame,6,101)) &&
            !ReceiverNotifications.SemicoLive(Alter(sharedFrame,7,3)) && !ReceiverNotifications.SemicoLive(sharedFrame[..64]) &&
            !ReceiverNotifications.SemicoLive(Alter(sharedFrame,5,3)) && listen.Observe(sharedFrame,20000) &&
            listen.Observe(Alter(sharedFrame,7,0),20001) && listen.Reading(receiverTarget,20002,out _).Percent==null,
            "被动接收忽略短帧、错页、睡眠、有线和越界值，断开即清空");
        sharedFrame=null;
        const string g271 = "35BB:A009";
        var audio = Make(g271);
        var output = Scan(audio,os:0);
        check(output[2] is {Kind:DeviceKind.Earbuds,Percent:0,ShowReceiver:false} &&
            calls.Count==0 && !G2Battery.Eligible(output[2]) &&
            FeedbackReport.Build(audio.Devices.ToArray(),trace.ToArray()).Contains("35BB:A009  WindowsBattery  Earbuds 0%"),
            "G2 系列 A009 三集合只补查同父 Windows 属性，保留零值且不发送 A209 命令");
        check(Scan(Make(g271),child:(port,parent,id)=>port.Feature==16?new(parent,id,null,null,62):null)[2]
            is {Percent:62} && calls.Count==0 && trace.Any(l=>l.Contains("WindowsUsbFunction")),
            "G2 的 MI_03 功能节点可独立提供模拟电量，不请求灯效或音效");
        var absent = Scan(Make(g271));
        check(absent[2] is {Percent:null,ShowReceiver:true,Online:false} && calls.Count==0 &&
            UiText.For(Language.Chinese).Description(absent[2]).Contains("若为无线 7.1") &&
            !UiText.For(Language.English).Description(output[2]).Contains("Bluetooth"),
            "G2 未报告系统电量时只显示接收器，不表示耳机开机");
        var broken = Make(g271);
        broken.Shared.RemoveAt(0);
        check(Scan(broken,os:77)[2] is {Percent:null,Connection:Connection.Dongle} && calls.Count==0,
            "A009 布局缺少一页时不借用 Windows 属性");
        var primaryAudio = Make(g271);
        DeviceReader.ReceiverInventory DualAudio(bool duplicate=false)
        {
            var receiver = Make(g271);
            var control = receiver.Shared.Last().Port;
            receiver.Standard.Add((g271,Parent(g271),control,DeviceReader.FeatureReport));
            receiver.Standard.Add((g271,Parent(g271),control,DeviceReader.InputReport));
            if (duplicate) receiver.Standard.Add(receiver.Standard.Last());
            return receiver;
        }
        check(Scan(DualAudio(),snapshotLevel:43,os:12)[2].Percent==43 &&
            calls is [BatteryProtocol.StandardHid,BatteryProtocol.StandardHid] &&
            Scan(DualAudio(),standard:0,snapshotLevel:43)[2].Percent==0 && calls is [BatteryProtocol.StandardHid] &&
            Scan(DualAudio(),deferred:true,snapshotLevel:43,os:55)[2].Percent==null && calls.Count==1 &&
            Scan(DualAudio(true),snapshotLevel:43,os:55)[2].Percent==55 && calls.Count==1,
            "G2 同一集合声明两种标准电量时补查输入快照，保留零值并排除忙碌与重复描述符");
        primaryAudio.Standard.Add((g271,Parent(g271),primaryAudio.Shared.Last().Port,DeviceReader.FeatureReport));
        check(Scan(primaryAudio,standard:23,os:77)[2].Percent==23 && calls is [BatteryProtocol.StandardHid],
            "A009 标准字段优先于系统补查，耳机行不重复");

        // A keyboard boot collection is also present on standalone mice.
        // Synthetic status data checks routing, not the accuracy of this firmware.
        var optical = new PhysicalInput(Parent("FFFF:0001"));
        optical.Observe(InputFunctions.Mouse,"USB Optical Mouse","",false);
        var touch = new PhysicalInput(Parent("FFFF:0002"));
        touch.Observe(InputFunctions.Other,"HID Touch Controller","",false);
        var combo = new PhysicalInput(Parent(hsComposite));
        combo.Observe(InputFunctions.Mouse | InputFunctions.Keyboard,"2.4G Mouse","",false);
        var wiredMouse = optical.Resolve(false)!;
        var six = Make(hsComposite);
        var inputs = new DeviceReader.ReceiverInventory([wiredMouse]);
        inputs.Ports.AddRange(six.Ports);
        var rowsWithMouse = Scan(inputs);
        var reportWithMouse = FeedbackReport.Build(inputs.Devices.ToArray(),trace.ToArray());
        check(wiredMouse is {Kind:DeviceKind.Mouse,Connection:Connection.Wired} &&
            UsbProfiles.Match("FFFF:0001",[new("fixture",1,2,6,0,0)])==null &&
            touch.Resolve(false)==null && combo.Resolve(false)==null &&
            rowsWithMouse is [{Kind:DeviceKind.Mouse,Percent:56},{Kind:DeviceKind.Keyboard,Id:""}] &&
            calls is [BatteryProtocol.Hs6209] && reportWithMouse.Contains("lower-priority Mouse FFFF:0001 Wired") &&
            reportWithMouse.Contains("panel Mouse 1EA7:0066 Receiver Current 56 model=-") &&
            reportWithMouse.Contains("empty Keyboard") && !reportWithMouse.Contains("fixture"),
            "六集合鼠标只读 FFB5 状态，保留独立有线鼠标，不把触控和启动键盘接口当成额外键盘");
        var hsTarget = Target(hsComposite,six.Ports.Select(x=>x.Port).ToArray());
        var standardMouse = Make(hsComposite);
        var statusCollection = standardMouse.Ports.Single(x=>x.Port.Is(0xffb5,1));
        standardMouse.Standard.Add((hsComposite,statusCollection.Parent,statusCollection.Port,DeviceReader.InputReport));
        check(Scan(standardMouse,standard:0)[0] is { Kind:DeviceKind.Mouse, Percent:0 } &&
            calls is [BatteryProtocol.StandardHid],
            "鼠标控制集合明确声明标准电量时优先采用零值，不再请求厂商状态");
        var failedStandard = Make(hsComposite);
        failedStandard.Standard.AddRange(standardMouse.Standard);
        check(Scan(failedStandard)[0].Percent==56 &&
            calls is [BatteryProtocol.StandardHid,BatteryProtocol.Hs6209] &&
            failedStandard.Devices.Count(d=>d.Kind==DeviceKind.Mouse)==1,
            "标准字段无响应后才回退到已匹配的鼠标协议，不重复添加设备");
        var idleStandard = Make(hsComposite);
        idleStandard.Standard.AddRange(standardMouse.Standard);
        check(Scan(idleStandard,deferred:true)[0].Percent==null && calls is [BatteryProtocol.StandardHid],
            "标准电量忙碌时不同时操作同一鼠标接口");
        var namedKeys = Make(hsComposite);
        var firstKey = namedKeys.Ports.First(p=>p.Port.Is(1,6));
        namedKeys.Ports[namedKeys.Ports.IndexOf(firstKey)] =
            (hsComposite, firstKey.Parent, firstKey.Port with {Product="Wireless Keyboard"});
        check(Scan(namedKeys,os:0)[1] is { Kind:DeviceKind.Keyboard,Percent:0 } && calls.Count==0 &&
              !namedKeys.Devices.Any(d=>d.Kind==DeviceKind.Mouse),
            "共享编号明确为无线键盘时只接受系统键盘零值，不发送鼠标查询");
        var pad = InputChecks.Usb("aigo N18max",InputFunctions.Mouse|InputFunctions.Keyboard,Parent(hsComposite))!;
        var padScan = Make(hsComposite);
        padScan.Devices.Add(pad);
        check(Scan(padScan,child:(p,parent,id)=>new(parent,id,p.Is(1,6)?68:56,null))[1]
            is { Name:"aigo N18max",Kind:DeviceKind.Keyboard,Percent:68 } && calls.Count==0 &&
            trace.Any(line=>line.Contains("WindowsHid")) &&
            UsbProfiles.Match(hsComposite,six.Ports.Select(x=>x.Port with {Product="aigo N18max"}).ToArray())==null,
            "N18max 数字键盘与鼠标共用六集合，父设备或产品名识别后排除鼠标查询及鼠标属性");
        var padGroup = Make(hsComposite);
        for(int i=0;i<padGroup.Ports.Count;i++)
            padGroup.Ports[i] = (hsComposite,firstKey.Parent,padGroup.Ports[i].Port with {Product="aigo N18max"});
        check(Scan(padGroup)[1] is {Name:"aigo N18max", Percent:null, ShowReceiver:true} && calls.Count==0 &&
            FeedbackReport.Build(padGroup.Devices.ToArray(),trace.ToArray()).Contains("model=aigo N18max") &&
            UsbProfiles.Match(hsComposite,six.Ports.Select(x=>x.Port with {Product="2.4G Mouse"}).ToArray())
                is {Profile.Protocol:BatteryProtocol.Hs6209},
            "同布局公开对照按准确名称区分数字键盘与鼠标，键盘无电量时只显示接收器");
        var mixedHs = Make(hsComposite);
        mixedHs.Ports.Add((hsComposite,firstKey.Parent,firstKey.Port with {Product="aigo N18max"}));
        mixedHs.Ports.Add((hsComposite,firstKey.Parent,firstKey.Port with {Product="2.4G Mouse"}));
        check(Scan(mixedHs,os:56)[1]==InputIdentity.BuiltIn && calls.Count==0 &&
            InputIdentity.WirelessKeyboard("aigo N18max Plus")==null,
            "产品名称冲突或仅为近似名称时不把共用编号的系统读数指派给数字键盘");
        var linkOnly = Session(hsTarget,_=>[Packet(8,0xb5,5,0x94,4,0,1,8),Packet(8,0xb5,0x67)]);
        check(!linkOnly.Any(d=>d.HasReading) && WidgetState.From([wiredMouse,..linkOnly],[]).Rows[0]==wiredMouse,
            "只有旧状态页和链路帧时不显示电量，不挤掉在线有线鼠标");
        var withKeys = new DeviceReader.ReceiverInventory([wiredMouse,InputIdentity.BuiltIn]);
        withKeys.Ports.AddRange(six.Ports);
        check(Scan(withKeys)[1]==InputIdentity.BuiltIn && calls is [BatteryProtocol.Hs6209] &&
            Scan(new DeviceReader.ReceiverInventory([wiredMouse]))[0]==wiredMouse && calls.Count==0,
            "独立键盘与六集合接收器并存时保留键盘，接收器移除后有线鼠标仍可入选");

        var vtLayout = Make(vt3).Ports.Select(t=>t.Port).ToArray();
        var vtTarget = Target(vt3,vtLayout);
        var pendingRapoo = Make(vt3);
        var rapooContainer = Guid.NewGuid();
        DeviceReader.ReadReceivers(pendingRapoo,t=>Task.FromResult(new DeviceReader.PollResult([t.Reading(null)])),
            _=>rapooContainer,(_,_)=>Task.FromResult<int?>(null),trace.Add,
            port=>new(Parent(vt3),rapooContainer,port.Is(1,6)?11:64,null)).GetAwaiter().GetResult();
        check(pendingRapoo.Devices.Single(d=>d.Kind==DeviceKind.Mouse).Percent==64 &&
            trace.Any(l=>l.Contains("24AE:1462  WindowsHid  Mouse 64%")),
            "VT3 等待首帧时只从同父同容器的鼠标和状态接口补查 Windows，排除宏键盘");
        var vtPort = vtTarget.Port;
        var pushedMouse = new ReceiverNotifications(BatteryProtocol.Rapoo,vt3);
        check(vtTarget.UseNotifications(true) && !vtTarget.UseNotifications(false) &&
            !(vtTarget with { Code="24AE:1464" }).UseNotifications(true) &&
            !new ReceiverNotifications(BatteryProtocol.Rapoo,"24AE:1464").Observe(status07,10_000),
            "只为匹配的 VT3 V2 常驻只读监听，单次诊断和其他雷柏保留原路径");
        foreach (var bad in new[]{(0,6),(1,3),(7,0),(8,0),(8,101),(13,0),(14,0)})
        {
            byte[] rejected = [..status07];
            rejected[bad.Item1]=(byte)bad.Item2;
            check(!pushedMouse.Observe(rejected,1000) && pushedMouse.Take(2000)==null,
                $"雷柏监听拒绝错页、空值和未配对报文 {bad}");
        }
        check(pushedMouse.Observe(status07,10_000) && pushedMouse.Take(30_000)==100 &&
            pushedMouse.Take(30_001)==null && !pushedMouse.Observe(status07,42_000) &&
            pushedMouse.Take(60_000)==100 && pushedMouse.Observe(status07,140_000) && pushedMouse.Take(230_000)==null,
            "雷柏在两轮扫描之间推送的电量可取一次，重复实报不刷屏，过期帧不沿用");
        byte[] changed07 = [..status07];
        changed07[8]=61;
        check(!pushedMouse.Observe(status07[..18],235_000) && pushedMouse.Observe(status07,236_000) &&
            pushedMouse.Observe(changed07,236_001) && pushedMouse.Take(236_002)==61,
            "雷柏监听跳过短帧，电量变化及时通知并只交付最新值");
        pushedMouse.Observe(status07,237_000);
        check(pushedMouse.Take(237_001,out var liveEvidence)==100 &&
            liveEvidence==new ProbeEvidence(ProbeReply.Notification,19) &&
            pushedMouse.Take(237_002,out var waitEvidence)==null && waitEvidence.Issue==ProbeIssue.Waiting,
            "监听只提交协议状态与报告长度，重复读取标为等待");
        pushedMouse.Observe(status07,238_000);
        pushedMouse.End(ProbeIssue.OpenFailed);
        check(pushedMouse.Take(238_001,out var failedEvidence)==null &&
            failedEvidence==new ProbeEvidence(Issue:ProbeIssue.OpenFailed),
            "监听句柄中断后丢弃未取电量，保留脱敏故障类型，不误报为等待");
        check(vtLayout.Length==12 && vtPort.Interface(1) && vtPort.Is(0xff00,2) && vtTarget.Passive &&
            new byte[]{0xbb,0xb8,0xb9,0xba}.All(end=>Replay(vtTarget,(null,[..status07[..^1],end]))==100),
            "VT3 V2 十二集合仅监听 MI_01 的 FF00:0002，公开四帧均读到 100%");
        var siblings = vtLayout.Where(p=>p!=vtPort).ToArray();
        check(UsbProfiles.Match(vt3,siblings)==null && UsbProfiles.Match(vt3,[..vtLayout,vtPort])==null &&
            UsbProfiles.Match(vt3,[..siblings,vtPort with {Path="hid&mi_02"}])==null &&
            UsbProfiles.Match(vt3,[..siblings,vtPort with {Input=18}])==null &&
            UsbProfiles.Match(vt3,[..siblings,vtPort with {Feature=19}])==null &&
            UsbProfiles.Match(vt3,[vtPort])==null,
            "缺鼠标接口、重复接口、错页和错误长度不进入雷柏电量监听");
        foreach (var (index,rejected) in new (int,byte)[]{(0,8),(1,0x24),(7,0),(7,4),(8,0),(8,101),(13,0x64),(14,0x47)})
        {
            byte[] otherFrame = [..status07];
            otherFrame[index] = rejected;
            check(Replay(vtTarget,(null,otherFrame))==null &&
                Session(vtTarget,_=>[status07[..18],otherFrame,status07]).Single().Percent==100,
                $"VT3 V2 忽略无效状态字节 {index}={rejected} 后继续收包");
        }
        foreach (var code in new[]{vt3,logitech})
        {
            var pair = Make(aula,code);
            var rowsForPair = Scan(pair,child:(_,_,_)=>null);
            var sanitized = FeedbackReport.Build(pair.Devices.ToArray(),trace.ToArray());
            check(rowsForPair[0].Percent==(code==vt3?100:65) &&
                rowsForPair[1] is {Kind:DeviceKind.Keyboard,Name:"",Percent:null,ShowReceiver:true} &&
                calls.Count==1 && sanitized.Contains("WindowsHid") && !sanitized.Contains("fixture") &&
                (code==vt3 ? sanitized.Contains("model=Rapoo VT3 V2") : sanitized.Contains("HidPlus  Mouse 65%")),
                code+" 独立鼠标与六集合键盘并存，模拟 HID++ 或回放报告 07，键盘无值不串用");
        }
        var g7Field = Make(g7);
        var audioControl = g7Field.Shared.Single(p=>p.Port.Interface(3));
        g7Field.Standard.Add((g7,audioControl.Parent,audioControl.Port,DeviceReader.InputReport));
        check(Scan(g7Field,standard:37,os:56).Last() is {Kind:DeviceKind.Earbuds,Percent:37} &&
            calls is [BatteryProtocol.StandardHid],"G7 仅在声明了标准电量时使用该字段，优先于系统备用读数");
        var g7Scan = Make(g7);
        var g7Ports = g7Scan.Shared.Select(t=>t.Port).ToArray();
        var headset = Scan(g7Scan).Single(d=>d.Kind==DeviceKind.Earbuds);
        check(headset is {Name:"AULA G7",ShowReceiver:true,Percent:null,Online:false} && calls.Count==0 &&
            FeedbackReport.Build(g7Scan.Devices.ToArray(),trace.ToArray()).Contains("model=AULA G7") &&
            UiText.For(Language.Chinese).Description(headset).Contains("暂无耳机电量"),
            "狼蛛 G7 普通版双接口只显示接收器，不声称耳机开机，不发送厂商查询");
        check(Scan(Make(g7),os:0).Last() is {Kind:DeviceKind.Earbuds,Percent:0,ShowReceiver:false} &&
            Scan(Make(g7),child:(_,p,id)=>new(p,id,82,null)).Last().Percent==82 &&
            Scan(Make(g7),child:(port,p,id)=>new(p,id,port.Interface(3)?22:82,null)).Last().ShowReceiver &&
            calls.Count==0,"G7 系统读数保留零值，冲突属性不显示百分比");
        foreach (var wrong in new[]{"AULA-G7Pro","AULA-G7 V2","","AULA-G7Max"})
            check(UsbProfiles.SharedInput(g7,Row(g7),[g7Ports[0] with {Product=wrong},g7Ports[1]])==null,
                "G7 排除冲突型号或无名称集合 "+wrong);
        check(UsbProfiles.SharedInput(g7,Row(g7),g7Ports[1..])==null &&
            UsbProfiles.SharedInput(g7,Row(g7),[g7Ports[0] with {Output=64},g7Ports[1]])==null &&
            UsbProfiles.SharedInput(g7,Row(g7),[g7Ports[0],g7Ports[1] with {Path="hid&mi_02"}])==null &&
            UsbProfiles.Match(g7,g7Ports)==null,"G7 不套用 Pro 协议，缺集合、错接口或长度不符不识别");
        var mixed = Make(glw,mouse65);
        var pair99=Make(glw,"5253:1021");
        for(int i=0;i<9;i++) pair99.Shared[i]=(glw,Parent(glw),pair99.Shared[i].Port with {Product="MCHOSE K99 V3 2.4G"});
        var ports99=pair99.Shared.Take(9).Select(x=>x.Port).ToArray();
        var portsA7=pair99.Shared.Skip(9).Select(x=>x.Port).ToArray();
        var k99=UsbProfiles.GlwTarget(UsbProfiles.SharedInput(glw,Row(glw),ports99)!,ports99)!;
        var both=Scan(pair99);
        check(both[0] is {Name:"MCHOSE A7 Pro",Percent:76} && both[1] is {Name:"MCHOSE K99 V3",Percent:36} &&
            calls.Count==2 && k99.Port.Interface(2),"迈从双接收器隔离，A7 Pro 公开帧和 K99 V3 合成帧");
        check(Replay(k99,(k99Read,K99(0)))==0 && Replay(k99,(k99Read,K99(228)))==100 &&
            Replay(k99,(k99Read,K99(101)))==null && Replay(k99,(k99Read,Alter(K99(36),4,0)))==null &&
            Replay(k99,(k99Read,Alter(K99(36),2,3)))==null && Replay(k99,(k99Read,K99(36)[..64]))==null,
            "K99 V3 电量边界、充电位、静态页、校验和及短帧");
        DeviceReader.RecordRequest(k99,100);
        check(!DeviceReader.CanPoll(k99,600099) && DeviceReader.CanPoll(k99,600100) &&
            DeviceReader.RecentlyActive(10,uint.MaxValue-5) && !DeviceReader.RecentlyActive(30000,0),
            "键盘十分钟限频与输入空闲跨计时器回绕");
        check(UsbProfiles.SharedInput(glw,"id",[ports99[0] with {Product="MCHOSE G87 V2 2.4G"},..ports99[1..]])?.Name=="" &&
            UsbProfiles.SharedInput("5253:1021","id",[portsA7[0] with {Product="MCHOSE A7"},..portsA7[1..]])==null &&
            UsbProfiles.SharedInput("5253:1021","id",portsA7[1..])==null &&
            !UsbProfiles.A7Control(portsA7[3]),"迈从冲突名称、缺集合和错误接口不查询");
        var inverted=a7Frame.Select((v,i)=>i==0?v:(byte)~v).ToArray();
        check(UsbQueries.A7Level(inverted)==76 && UsbQueries.A7Level(a7Frame)==76 &&
            UsbQueries.A7Level(Alter(a7Frame,11,0))==0 && UsbQueries.A7Level(Alter(a7Frame,11,101))==null &&
            UsbQueries.A7Level(Alter(a7Frame,10,0))==null && UsbQueries.A7Level(Alter(a7Frame,2,0))==null &&
            UsbQueries.A7Level(a7Request)==null && UsbQueries.A7Level(a7Frame[..20])==null &&
            UsbQueries.A7Level(Alter(Packet(65,a7Frame),64,1))==null,"A7 Pro 正反码和零值，排除回显、断联、错页和异常填充");
        var internalPorts = Make(internalKb).Shared.Select(x=>x.Port).ToArray();
        var layout = mixed.Shared.Select(x=>x.Port).ToArray();
        var named = UsbProfiles.SharedInput(glw,Row(glw),layout)!;
        var glwTarget = UsbProfiles.GlwTarget(named,layout)!;
        var panel = Scan(mixed);
        check(internalPorts.Length+layout.Length+mixed.Ports.Count==26 && UsbProfiles.Match(internalKb,internalPorts)==null &&
            UsbProfiles.SharedInput(internalKb,Row(internalKb),internalPorts)==null &&
            panel[0].Percent==63 && panel[1].Percent==37 && panel[1].Id==Row(glw) &&
            panel[1].Name=="MCHOSE G87 V2" && glwTarget.Port.Interface(1) && glwTarget.Port.Is(1,0) &&
            FeedbackReport.Build(mixed.Devices.ToArray(),trace.ToArray()).Contains("model=MCHOSE G87 V2"),
            "G87 V2 九集合与 FA65 七集合并存，模拟查询选活动槽并保留鼠标读数，排除另一组十集合");
        foreach (var product in new[]{"","MCHOSE K87S 2.4G","MCHOSE G87 V2 2.4G-extra"})
        {
            var unknown=Make(glw);
            for (int i=0;i<unknown.Shared.Count;i++)
                unknown.Shared[i]=(glw,Parent(glw),unknown.Shared[i].Port with {Product=product});
            var receiver=Scan(unknown)[1];
            check(receiver.Id==Row(glw) && receiver.ShowReceiver && receiver.Name=="" &&
                !receiver.HasReading && calls.Count==0,"3837:3033 无精确型号时只显示键盘接收器，不发查询");
        }
        var conflicting=layout.ToArray();
        conflicting[2]=conflicting[2] with {Product="other"};
        check(UsbProfiles.GlwTarget(named,conflicting)==null && UsbProfiles.GlwTarget(named,layout[1..])==null &&
            UsbProfiles.GlwTarget(named,[..layout,layout[1]])==null &&
            UsbProfiles.GlwTarget(named,[layout[0],layout[1] with {Output=64},..layout[2..]])==null,
            "G87 V2 不接受型号冲突、缺失、重复和错误报告长度");
        var cap65 = new DeviceReader.BatteryCaps { Bits=8, Count=64 };
        check(DeviceReader.GlwField(cap65) && DeviceReader.GlwField(cap65 with {Count=1}) &&
            !DeviceReader.GlwField(cap65 with {Report=1}) && !DeviceReader.GlwField(cap65 with {Count=63}),
            "GLW 单个无编号值字段兼容固定用途，拒绝错误报告号和截短数组");
        byte[] Alter(byte[] bytes,int position,byte value)
        {
            byte[] copy=bytes.ToArray(); copy[position]=value; return copy;
        }
        check(Replay(glwTarget,(baseRead,baseReply),(profileRead,Alter(profileReply,41,0)),(tailRead,tailReply))==0 &&
            Replay(glwTarget,(baseRead,baseReply),(profileRead,Alter(profileReply,41,101)),(tailRead,tailReply))==null &&
            Replay(glwTarget,(baseRead,baseReply),(profileRead,profileReply),(tailRead,null))==null &&
            Replay(glwTarget,(baseRead,baseReply),(profileRead,profileReply),(tailRead,profileReply))==null,
            "GLW 模拟保留真实零，拒绝越界和不完整的状态页");
        check(Replay(glwTarget,(baseRead,baseRead))==null && Replay(glwTarget,(baseRead,baseReply[..64]))==null &&
            Replay(glwTarget,(baseRead,Alter(baseReply,9,4)))==null && Replay(glwTarget,(baseRead,Alter(baseReply,11,3)))==null &&
            Replay(glwTarget,(baseRead,baseReply),(profileRead,Alter(profileReply,6,0)))==null &&
            Replay(glwTarget,(baseRead,baseReply),(profileRead,Alter(profileReply,2,4)))==null,
            "GLW 拒绝回显、短帧、错误槽号、冲突映射、错页及错命令");
        var fixedReport=Make(compx);
        for (int i=0;i<fixedReport.Shared.Count;i++)
            fixedReport.Shared[i]=(compx,Parent(compx),fixedReport.Shared[i].Port with {Product="K600S"});
        check(Scan(fixedReport)[1] is {ShowReceiver:true,Percent:null} && calls.Count==0,
            "K600S 的 8 字节固定 Feature 不当电量，不发送 17 字节请求");
        const string miPath = @"\\?\hid#vid_1a2c&pid_7fff&mi_02&col01#fixture";
        check(DeviceReader.MatchesUsbFunction(miPath,@"USB\VID_1A2C&PID_7FFF&MI_02\fixture") &&
            !DeviceReader.MatchesUsbFunction(miPath,@"USB\VID_1A2C&PID_7FFF&MI_01\fixture") &&
            !DeviceReader.MatchesUsbFunction(miPath,@"USB\VID_1A2C&PID_7FFE&MI_02\fixture") &&
            !DeviceReader.MatchesUsbFunction(miPath,@"USB\VID_1A2C&PID_7FFF\fixture&MI_02") &&
            !DeviceReader.MatchesUsbFunction(miPath,@"USB\VID_1A2C&PID_7FFF&MI_020\fixture") &&
            !DeviceReader.MatchesUsbFunction(@"hid#vid_1a2c&pid_7fff#fixture&mi_02",@"USB\VID_1A2C&PID_7FFF&MI_02\fixture"),
            "USB 功能节点须匹配硬件编号和完整 MI 字段，不从实例后缀取编号");
        foreach (var code in new[]{aula,compx,keyboard,green})
        {
            var sample = Make(code);
            if (code==green)
            {
                var control=sample.Shared.Single(x=>x.Port.Page==0xffb5);
                sample.Shared.Remove(control);
                sample.Shared.Add((code,control.Parent,control.Port with {Product=""}));
            }
            int index = code==green ? 0 : 1;
            int level = code==compx ? 0 : 41;
            var rows=Scan(sample,child:(port,parent,id) => {
                if (port.Is(1,index==0 ? 6 : 2) || port.Page==0xff59) throw new Exception("wrong function");
                if (port.Page==1) return new(parent,id,255,null);
                return code==aula ? new(parent,id,level,null) : new(parent,id,null,level);
            });
            var report=FeedbackReport.Build(sample.Devices.ToArray(),trace.ToArray());
            check(rows[index].Percent==level && !rows[index].ShowReceiver && report.Contains("WindowsHid  ") &&
                !report.Contains("fixture") && (code==keyboard ? calls is [BatteryProtocol.Sonix] : calls.Count==0),
                code+" 的模拟 Windows 子设备或接口电量可独立补读，保留 0%，不查模拟键鼠和灯效页");
            var onlyFunction = new DeviceReader.ReceiverInventory([InputIdentity.BuiltIn]);
            onlyFunction.Ports.AddRange(sample.Ports);
            onlyFunction.Shared.AddRange(sample.Shared);
            var functionRows=Scan(onlyFunction,child:(port,parent,id) => {
                if (port.Page==1) return null;
                if (!DeviceReader.MatchesUsbFunction(port.Path,parent.Replace(@"\fixture","&"+DeviceReader.InterfaceTag(port.Path).Trim()+@"\fixture")))
                    throw new Exception("invalid USB function");
                return new(parent,id,255,null,level);
            });
            var functionReport=FeedbackReport.Build(onlyFunction.Devices.ToArray(),trace.ToArray());
            check(functionRows[index].Percent==level && !functionRows[index].ShowReceiver &&
                functionReport.Contains("WindowsUsbFunction  ") && !functionReport.Contains("fixture") &&
                (code==keyboard ? calls is [BatteryProtocol.Sonix] : calls.Count==0),
                code+" 仅复合 USB 功能节点提供电量时补读，不发额外命令，诊断只标注来源");
        }
        check(Scan(Make(aula),child:(_,parent,id)=>new(parent,id,null,23,65))[1].ShowReceiver &&
            trace.Any(l=>l.Contains("Ambiguous")) &&
            Scan(Make(compx),child:(_,parent,id)=>new(parent,id,0,null,0))[1].Percent==0 &&
            !trace.Any(l=>l.Contains("WindowsUsbFunction")) &&
            Scan(Make(aula),child:(_,parent,id)=>new(parent,id,null,null,101))[1].ShowReceiver &&
            Scan(Make(aula),child:(_,parent,id)=>new(parent+"x",id,null,null,44))[1].ShowReceiver &&
            Scan(Make(aula),child:(_,parent,id)=>new(parent,Guid.NewGuid(),null,null,44))[1].ShowReceiver,
            "功能节点和 HID 读数冲突、热拔插换父级、容器变化、未知值时不串电量，一致零值仍显示");
        check(Scan(Make(aula),os:0,child:(_,_,_)=>throw new Exception("unnecessary"))[1].Percent==0 &&
            Scan(Make(hsMouse),child:(_,_,_)=>throw new Exception("unnecessary"))[0].Percent==88,
            "父设备真实零值和已验证厂商读数优先，不追加子设备属性查询");
        check(Scan(Make(compx),child:(_,p,id)=>new(p,id,62,63))[1].ShowReceiver &&
            trace.Any(l=>l.Contains("WindowsHid") && l.Contains("Ambiguous")) &&
            Scan(Make(aula),child:(_,p,id)=>new(p+"x",id,88,88))[1].ShowReceiver &&
            Scan(Make(aula),child:(_,p,_)=>new(p,Guid.NewGuid(),82,82))[1].ShowReceiver &&
            Scan(Make(aula),child:(_,p,id)=>new(p,id,101,255))[1].ShowReceiver,
            "子设备和接口电量冲突、父设备变化、容器不符或越界时不显示百分比");
        DeviceReader.ReceiverInventory TwoFields(bool duplicate=false)
        {
            var scan = Make(compx);
            var feature = scan.Shared.Single(t=>t.Port.Page==0xff02);
            var input = scan.Shared.Single(t=>t.Port.Page==0xff01);
            // The descriptor scan has no product string on Standard entries.
            scan.Standard.Add((compx,feature.Parent,feature.Port with {Product=""},DeviceReader.FeatureReport));
            scan.Standard.Add((compx,input.Parent,input.Port with {Product=""},DeviceReader.InputReport));
            if (duplicate) scan.Standard.Add(scan.Standard.Last());
            return scan;
        }
        check(Scan(TwoFields(),snapshotLevel:68)[1].Percent==68 &&
            calls is [BatteryProtocol.StandardHid,BatteryProtocol.StandardHid] &&
            Scan(TwoFields(),standard:0,snapshotLevel:68)[1].Percent==0 && calls is [BatteryProtocol.StandardHid] &&
            Scan(TwoFields(),deferred:true,snapshotLevel:68)[1].ShowReceiver && calls is [BatteryProtocol.StandardHid] &&
            Scan(TwoFields(true),snapshotLevel:68)[1].ShowReceiver && calls is [BatteryProtocol.StandardHid] &&
            Scan(TwoFields(),os:31)[1].Percent==31 && calls is [BatteryProtocol.StandardHid,BatteryProtocol.StandardHid],
            "FA70 仅在标准 Feature 失败时补查唯一标准输入电量，保留零值，跳过忙碌和歧义，双失败仍查 Windows");
        foreach (var code in new[]{aula,compx})
        {
            var extra=Make(code);
            int expected=code==aula ? 42 : 77;
            var rows=Scan(extra,child:(port,parent,id) =>
                port.Page==0xff01 && port.Interface(1)
                    ? new(parent,id,null,DeviceReader.WindowsLevel(null,(byte)(100+expected))) : null);
            check(rows[1].Percent==expected && !rows[1].ShowReceiver && calls.Count==0 &&
                trace.Any(l=>l.Contains("WindowsHid  Keyboard "+expected+"%")),
                code+" 在 MI_01 短报告集合仅读 Windows 属性，不打开输入流，不解析厂商按键字节");
            check(Scan(Make(code),child:(port,parent,id) => port.Page==0xff01 && port.Interface(1)
                ? new(parent,id,null,DeviceReader.WindowsLevel(null,(byte)201)) : new(parent,id,55,null))[1].Percent==55 &&
                Scan(Make(code),child:(port,parent,id) => port.Page==0xff01 && port.Interface(1)
                ? new(parent,id,null,DeviceReader.WindowsLevel(null,(byte)166)) : new(parent,id,55,null))[1].ShowReceiver &&
                trace.Any(l=>l.Contains("Ambiguous")) && calls.Count==0,
                code+" 组合电量的未知值不污染有效读数，短报告节点与其他节点冲突时拒绝显示");
        }
        var silent = Make(aula);
        var namedKeyboard = new BatteryDevice(Row(green),"UGREEN Keyboard",DeviceKind.Keyboard,null,Connection.Usb);
        var composite = new DeviceReader.ReceiverInventory([namedKeyboard]);
        composite.Shared.AddRange(Make(green).Shared);
        check(Scan(composite)[1].Id==namedKeyboard.Id && calls.Count==0 &&
            !composite.Devices.Any(d=>d.Kind==DeviceKind.Mouse),
            "父设备已确认键盘时不能由泛称绿联接收器覆盖，也不执行鼠标备用查询");
        var different = Make(aula);
        for (int i=0; i<different.Shared.Count; i++)
        {
            var item = different.Shared[i];
            different.Shared[i] = (item.Code,item.Parent,item.Port with {Product="ATAS ZA641"});
        }
        check(Scan(different)[1] is {Name:"",Kind:DeviceKind.Keyboard,ShowReceiver:true,Percent:null} &&
            calls.Count==0 && !FeedbackReport.Build(different.Devices.ToArray(),trace.ToArray()).Contains("S98"),
            "与 S98 六集合相同的其他键盘不冒用型号或厂商协议");
        var generic = Make(compx);
        var status = new DeviceReader.BatteryCaps { Page=0xff02,Usage=2,Report=6,Bits=8,Count=7,Max=255,Absolute=1 };
        check(!status.Valid && Scan(generic)[1] is {Name:"",ShowReceiver:true,Percent:null} && calls.Count==0 &&
            generic.Shared.Single(t=>t.Port.Page==0xff02).Port.Feature==8,
            "九集合 FA70 的七字节状态数组不是标准电量，不索取第九字节或推断 RK98");
        silent.Devices.Add(new(Row(aula),"",DeviceKind.Keyboard,null,Connection.Usb));
        check(Scan(silent) is [_,{Kind:DeviceKind.Keyboard,ShowReceiver:true,Percent:null}] &&
            calls.Count==0 && silent.Devices.Count==2 && trace.Any(l=>l.Contains("WindowsBattery")),
            "完整扫描将无线键盘从 USB 行改为接收器，系统无值时不查询灯效接口或填充百分比");
        var unrelated = Make(aula,hsMouse);
        check(Scan(unrelated) is [{Kind:DeviceKind.Mouse,Percent:88},{Kind:DeviceKind.Keyboard,Percent:null,ShowReceiver:true}] &&
            calls is [BatteryProtocol.Hs6209],"无线键盘没有读数时，独立鼠标的有效电量不能填到键盘行");
        var combined = Make(aula,hsMouse);
        check(Scan(combined,os:0) is [{Percent:88},{Percent:0,ShowReceiver:false}] && calls is [BatteryProtocol.Hs6209],
            "无线键盘从本机系统属性取得零电量时保留独立鼠标读数，不访问键盘厂商端点");
        var zero = FeedbackReport.Build(combined.Devices.ToArray(),trace.ToArray());
        check(zero.Contains("WindowsBattery  Keyboard 0%") && zero.Contains("Mouse 88%  reply=Matched bytes=8 issue=None") &&
            !zero.Contains("fixture"),"空说明反馈可区分 Windows 的真实零值与独立鼠标的 8 字节模拟应答");
        var twins = Make(aula);
        string other = Parent(aula).Replace("fixture","second");
        foreach (var (code,_,port) in twins.Shared.ToArray())
            twins.Shared.Add((code,other,port with {Path=port.Path.Replace("fixture","second")}));
        var sameId = Scan(twins,osReading:parent=>parent==other ? 17 : 83);
        check(sameId[1].Id=="usb:"+other && sameId[1].Percent==17 && calls.Count==0 &&
            twins.Devices.Single(d=>d.Id==Row(aula)).Percent==83 &&
            !FeedbackReport.Build(twins.Devices.ToArray(),trace.ToArray()).Contains("second"),
            "同编号双接收器只取各自的模拟系统值，低电量优先且诊断不含实例路径");
        var byChild = Make(aula);
        byChild.Shared.AddRange(twins.Shared.Where(t=>t.Parent==other));
        var separate = Scan(byChild,child:(_,parent,id)=>new(parent,id,null,parent==other ? 21 : 79));
        check(separate[1].Percent==21 && separate[1].Id=="usb:"+other &&
            byChild.Devices.Single(d=>d.Id==Row(aula)).Percent==79 && calls.Count==0,
            "同一型号两套设备并存，子接口电量只回填各自的物理键盘");
        check(Scan(Make(aula),child:(port,p,id)=>new(p,id,port.Page==1?69:42,null))[1].ShowReceiver &&
            trace.Last().Contains("Ambiguous"),
            "同一接收器的不同接口读数不一致时不任选一个");
        var levels = Make(compx,green);
        var wired = Gamepads.Decode(0,0,new(){Type=1,Level=3})!;
        levels.Devices.Add(wired);
        levels.Devices.Add(new(Row(green),"",DeviceKind.Mouse,null,Connection.Usb));
        check(Scan(levels,osReading:p=>p==Parent(green)?100:54) is
            [{Kind:DeviceKind.Mouse,Percent:100},{Kind:DeviceKind.Keyboard,Percent:54},
             {Kind:DeviceKind.Gamepad,Connection:Connection.Wired,Percent:null}] &&
            calls.Count==0 && levels.Devices.Count==4,
            "合并两组独立系统电量，移除旧 USB 行，不向绿联或八字节键盘发送命令");
        var none = Make(compx,green);
        none.Devices.Add(wired);
        var noLevels = Scan(none);
        var noDataReport = FeedbackReport.Build(none.Devices.ToArray(),trace.ToArray());
        var withPad = Make(compx,green);
        withPad.Devices.Add(Gamepads.FromReport(wired,40,100,null,null)!);
        var withBand = Scan(withPad,child:(_,_,_)=>null);
        check(withBand is [{ShowReceiver:true,Percent:null},{ShowReceiver:true,Percent:null},
            {Kind:DeviceKind.Gamepad,Percent:null,Band:ChargeBand.Low}] &&
            calls.Count==0 && trace.Count(l=>l.Contains("WindowsHid") && l.Contains("NoValue"))==2 &&
            WidgetArtwork.CompactStatus(withBand[2],UiText.For(Language.English),false)=="Low",
            "绿联和 FA70 都无读数时手柄独立补充模拟档位，紧凑模式不显示合成百分比");
        check(noLevels is [{ShowReceiver:true,Percent:null},{ShowReceiver:true,Percent:null},
                {Kind:DeviceKind.Gamepad,Connection:Connection.Wired,Percent:null,Band:null}] &&
            calls.Count==0 && !noDataReport.Contains("Hs6209") && noDataReport.Contains("panel Gamepad - Wired Current -") &&
            UiText.For(Language.Chinese).ConnectionLabel(noLevels[2])=="有线" &&
            WidgetArtwork.CompactStatus(noLevels[2],UiText.For(Language.English),false)=="Wired",
            "十五集合无电量时保留两个接收器，手柄按 XInput 有线状态显示，不猜测百分比或档位");
        check(ReceiverCache.CacheIdentity(noLevels[0])!=noLevels[0].Id &&
            ReceiverCache.CacheIdentity(noLevels[0])==ReceiverCache.CacheIdentity(noLevels[0] with {Percent=100}) &&
            ReceiverCache.CacheIdentity(noLevels[1])==noLevels[1].Id &&
            ReceiverCache.CacheIdentity(noLevels[0] with {Id=Row(hsMouse)})==Row(hsMouse),
            "仅隔离绿联鼠标旧版来源不明的缓存，新读数和恢复使用同一键");
        check(Scan(Make(green),os:56)[0].Percent==56 && calls.Count==0 &&
            Scan(Make(green),child:(_,p,id)=>new(p,id,null,0))[0].Percent==0 && calls.Count==0,
            "绿联保留 Windows 报告的 56% 和零值，不按数字过滤");
        foreach (var code in new[]{vgn,green})
        {
            DeviceReader.ReceiverInventory WithField()
            {
                var sample = code==green ? Make(green,compx) : Make(keyboard,vgn);
                var port = sample.Shared.Single(t=>t.Code==code && t.Port.Page==(code==green?0xffb5:0xff04));
                sample.Standard.Add((code,port.Parent,port.Port,DeviceReader.InputReport));
                return sample;
            }
            var ok = WithField();
            var control = ok.Standard.Single();
            if (code==vgn)
            {
                var target = new UsbTarget(code,new(BatteryProtocol.DragonflyStatus,""),control.Port,InputId:Row(code));
                var field = DeviceReader.StandardTarget(code,new(Row(code),"",DeviceKind.Mouse,null,Connection.Receiver),
                    [(control.Port,DeviceReader.InputReport)])!;
                check(DeviceReader.CanPoll(field,0) && DeviceReader.CanPoll(target,1) && !DeviceReader.CanPoll(field,2),
                    code+" 标准电量与专用协议共用接口时，两种查询分别限频");
            }
            check(Scan(ok,0)[0].Percent==0 && calls.Contains(BatteryProtocol.StandardHid) &&
                !calls.Any(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus),
                code+" 系统 HID 返回真实 0% 时不再发送厂商查询");
            var busy = WithField();
            var held = Scan(busy,os:91,deferred:true);
            check(held[0].Percent==null && !calls.Any(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus) &&
                trace.Any(l=>l.Contains("StandardHid") && l.Contains("pending")),
                code+" 接口占用或限频时不叠加查询，不用备用属性冒充最新电量");
            var unnamed = WithField();
            for (int i=0;i<unnamed.Shared.Count;i++)
            {
                var item = unnamed.Shared[i];
                if (item.Code==code) unnamed.Shared[i]=(item.Code,item.Parent,item.Port with { Product="" });
            }
            check(Scan(unnamed)[0].Percent==null && !calls.Any(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus),
                code+" 标准读取失败且接收器身份不明时不追加厂商命令");
            var miss = WithField();
            var rows = Scan(miss);
            var feedback = FeedbackReport.Build(miss.Devices.ToArray(),trace.ToArray());
            if (code==green)
            {
                check(rows[0] is {ShowReceiver:true,Percent:null} && rows[0].Id==Row(code) &&
                    calls is [BatteryProtocol.StandardHid] && feedback.Contains("issue=ReadFailed") &&
                    !feedback.Contains("Hs6209") && !feedback.Contains("fixture") &&
                    Scan(WithField(),os:100)[0].Percent==100 && calls is [BatteryProtocol.StandardHid] &&
                    Scan(WithField(),56)[0].Percent==56 && calls is [BatteryProtocol.StandardHid],
                    "绿联标准读取失败仅补查系统来源，成功时保留标准值");
                continue;
            }
            check(feedback.Contains("StandardHid  无有效读数 / no valid reply  reply=None bytes=0 issue=ReadFailed") &&
                feedback.Contains("Mouse 69%  reply=Matched bytes=21") &&
                feedback.Contains("Sonix  无有效读数 / no valid reply  reply=Rejected bytes=33 issue=NoValue") &&
                !feedback.Contains("DEAD") && !feedback.Contains("fixture"),
                code+" 反馈保留主协议失败与备用读取结果，拒绝的键盘报文只保留长度和状态");
            check(rows[0].Id==Row(code) && rows[0].Percent==69 && rows[1].ShowReceiver && rows[1].Percent==null &&
                trace.Any(l=>l.StartsWith(code+"  StandardHid") && l.Contains("no valid reply")) &&
                trace.Any(l=>l.StartsWith(code+"  ") && l.Contains("Mouse ")) &&
                miss.Devices.Count(d=>d.Kind==DeviceKind.Mouse)==1 &&
                calls.Count(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus)==1,
                code+" 声明了标准电量却读取失败时，仍查询已确认的接收器并只保留一行");
        }
    }
}
