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
            DeviceReader.CanPoll(lb,0) && !DeviceReader.LingbaoRefresh(lb,()=>false,0) &&
            DeviceReader.CanPoll(lb,1500) && DeviceReader.LingbaoRefresh(lb,()=>true,1500) &&
            !DeviceReader.CanPoll(lb,61499) && DeviceReader.CanPoll(lb,61500),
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
            Read(active) is {Percent:65,Online:true} && Read(fakeFull) is {Percent:65,Age:ReadingAge.Historical} &&
            DeviceReader.LingbaoSample(lb,()=>fakeFull,_=>true).Percent == null &&
            Read(wrong).Percent == null && Read(sample[..32]).Percent == null &&
            DeviceReader.LingbaoSample(lb,()=>wrong,_=>throw new Exception("unknown receiver")).Percent == null,
            "M536 公开 65% 陈旧帧只显示上次读数，模拟活动帧可用，充电占位和错误型号不产生电量");

        HidPort[] complete = [feature,companion,new("mouse",1,2,8,0,0),new("keys",1,6,8,0,0),
            new("media",12,1,3,0,0),new("other",1,0,16,0,0)];
        var cold = Target(lb.Code, complete);
        var empty = new byte[33];
        int requests = 0, reads = 0;
        var start = DeviceReader.LingbaoSample(cold,()=>++reads <= 2 ? empty : active,
            q=>++requests == 1 && q.SequenceEqual(Packet(33,15,1,0x30,0,1,1)));
        check(start is {Percent:65,Online:true} && reads == 3 && requests == 1 &&
            DeviceReader.LingbaoSample(cold,()=>empty,_=>true).Percent == null &&
            DeviceReader.LingbaoSample(lb,()=>empty,_=>throw new Exception()).Percent == null &&
            DeviceReader.LingbaoSample(cold,()=>wrong,_=>throw new Exception()).Percent == null &&
            !Target(lb.Code,[..complete,companion]).LingbaoLayout &&
            !Target(lb.Code,complete[..5]).LingbaoLayout,
            "灵豹冷启动需完整六集合，延迟响应只查询一次，拒绝错误身份、空回复和不完整布局");

        var busy = active.ToArray(); busy[3] = 1;
        var lbSequence = new Queue<byte[]?>([empty,Packet(33,15,1,0x30,0,1,1),busy,null,active]);
        var delays = new List<int>();
        int sent = 0;
        var recovered = DeviceReader.LingbaoSample(cold,()=>lbSequence.Dequeue(),_=>++sent == 1,delays.Add);
        check(recovered is {Percent:65,Age:ReadingAge.Current} && sent == 1 &&
            lbSequence.Count == 0 && delays.SequenceEqual(new[]{100,100,100}),
            "灵豹首次查询遇到回显、忙和短暂失败后恢复，三次重读只发一次查询");
        var unrelated = active.ToArray(); unrelated[2]=0x31;
        check(DeviceReader.LingbaoSample(lb,()=>active,_=>false) is {Percent:65,Age:ReadingAge.Historical} &&
            DeviceReader.LingbaoSample(lb,()=>active,_=>true) is {Percent:65,Age:ReadingAge.Historical} &&
            DeviceReader.LingbaoSample(lb,()=>busy,_=>true).Percent == null && Read(unrelated).Percent == null,
            "灵豹查询未受理或重复样本仅保留上次电量，拒绝忙状态和其他命令");
        var preflight = new Queue<byte[]?>([null,Packet(33,15,1,0x30,0,1,1),busy,old,active]);
        delays.Clear();
        sent = 0;
        var recoveredAtOpen = DeviceReader.LingbaoSample(cold,()=>preflight.Dequeue(),
            _=>preflight.Count == 1 && ++sent == 1,delays.Add);
        check(recoveredAtOpen is {Percent:65,Age:ReadingAge.Current} && sent == 1 && preflight.Count == 0 &&
            delays.SequenceEqual(new[]{100,100,100}) &&
            DeviceReader.LingbaoSample(cold,()=>busy,_=>throw new Exception()).Percent == null &&
            DeviceReader.LingbaoSample(cold,()=>null,_=>throw new Exception()).Percent == null &&
            DeviceReader.LingbaoSample(cold,()=>unrelated,_=>false).Percent == null,
            "灵豹首读失败、回显和忙状态只重读，核实身份再刷新，其他命令不作历史电量");

        var keyboard = Port(0xff60,0x61,33);
        var sibling = new HidPort("hid&mi_04",0xff59,0x61,65,65,0);
        var aula = Target("0C45:FEFE",keyboard with {Product="MINI 60 HE Pro Dongle"},sibling);
        var hfd = Packet(33,0,0xaa,0x10,0x18);
        var info = Packet(33,0,0x55,0x10,0x18); info[26]=76;
        var stale = info.ToArray(); stale[4]=0x18;
        var f87 = Target(aula.Code,keyboard with {Product="AULA F87ProV2D Dongle"},sibling);
        check(Replay(f87,(hfd,null),(hfd,info)) == 76 && Replay(f87,(hfd,null),(hfd,null)) == null &&
            Replay(f87,(hfd,info)) == 76 && Replay(f87,(hfd,stale)) == null &&
            Replay(f87,(hfd,hfd)) == null && Replay(aula,(hfd,null)) == null,
            "F87ProV2 唤醒时只重试一次无回复查询，错页、回显和 MINI 60 不重试");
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
        // Public X-Battery 9595038 capture: 32 payload bytes plus Windows ID.
        // Only the identity prefix is recorded. Padding and checksum are simulated.
        var m75Control = keyboard with { Product="2.4G Dongle",RadioRevision=0x0138,
            Path=@"\\?\hid#vid_0c45&pid_fefe&mi_03#fixture#{hid}" };
        var radio=Target(aula.Code,m75Control,sibling);
        var level99=Hex("00 20 01 00 63 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 84");
        var idQuery=Packet(33,0,2); idQuery[32]=2;
        byte[] Identity(byte product)
        {
            var frame=Packet(33,0,2,0,0,0x40,0,0x30,0,0x45,0x0c,product,0x80,0x13);
            frame[32]=unchecked((byte)frame.Sum(x=>(int)x));
            return frame;
        }
        var paired75=Identity(6);
        var sample75=radio.Reading(Replay(radio,(status,level99),(idQuery,paired75)));
        check(radio.Profile.Protocol==BatteryProtocol.SonixRadio && radio.Port==m75Control &&
            sample75 is {Name:"",Percent:99,Kind:DeviceKind.Keyboard} &&
            !FeedbackReport.Build([sample75],[]).Contains("M75") &&
            radio.Reading(null) is {Name:"",ShowReceiver:true},
            "M75 公开 99% 状态帧结合模拟配对身份，8006 共用编号不推断品牌");
        check(Replay(radio,(status,null))==null && Replay(radio,(status,status))==null &&
            Replay(radio,(status,level99[..32]))==null && Replay(radio,(status,Change(level99,32,0)))==null &&
            Replay(radio,(status,level99),(idQuery,Identity(10)))==null &&
            Replay(radio,(status,level99),(idQuery,Change(paired75,32,0)))==null &&
            Replay(radio,(status,level99),(idQuery,idQuery))==null &&
            Replay(radio,(status,level99),(idQuery,null))==null,
            "M75 状态错误不发身份查询，缺失、回显、同系列不同产品和错误校验均不出读数");
        check(Target(aula.Code,m75Control with {RadioRevision=0x0139}).Profile.Protocol!=BatteryProtocol.SonixRadio &&
            Target(aula.Code,m75Control with {Path=m75Control.Path.Replace("03#","03&col01#")}).Profile.Protocol!=BatteryProtocol.SonixRadio &&
            Target(aula.Code,m75Control with {Product="Other"}).Profile.Protocol!=BatteryProtocol.SonixRadio &&
            UsbProfiles.Match(aula.Code,[m75Control,m75Control])==null &&
            UsbProfiles.Match(aula.Code,[m75Control,sibling with {Product="Other"}])==null &&
            UsbProfiles.Match(aula.Code,[m75Control,sibling with {Page=0xff60}])==null &&
            !DeviceReader.ByteReport(new DeviceReader.BatteryCaps {Report=1,Bits=8,Count=32},0,33),
            "M75 专用路径排除其他版本、分集合、异名、重复控制口和编号报告");
        Hex("02 00 05 00 02").CopyTo(info,21);
        check(Replay(x87,(ping,info)) == 76 && Replay(x87,(ping,null),(status,sonix)) == 62 &&
            Replay(ajazz,(status,sonix)) == 62 && Replay(ajazz,(status,null),(hfd,info)) == null &&
            Replay(Target(aula.Code,keyboard),(status,sonix)) == 62,
            "X87 验证身份后取电量，AK980 优先原有查询，普通 SONiX 仍独立工作");

        // Published AK820 MAX Plus capture (#2854). Add the Windows ID slot.
        const string akName = "AJAZZ AK820MAX";
        var akControl = keyboard with {Product=akName};
        var akPeer = sibling with {Product=akName};
        var ak820 = Target(aula.Code,akControl,akPeer);
        var mainPage = Hex("00 55 10 18 00 00 00 00 00 00 00 00 92 45 0c 44 80 49 01 00 00 66 01 04 10 02 63 00 00 05 00 00 00");
        var endPage = Hex("00 55 10 18 18 00 00 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 04 10 02 63 00 00 00 00 00 00");
        var next = Packet(33,0,0xaa,16,24,24,0,0,1);
        var zero = status.ToArray(); zero[8]=1; zero[32]++;
        var genericFe = Target(aula.Code,keyboard,sibling);
        ProbeReply RejectedStatus(byte[] packet)
        {
            var observation = new ProbeObservation();
            if (Session(genericFe,_=>[packet],observation:observation).Single().HasReading)
                throw new Exception("invalid battery");
            return observation.Evidence.Reply;
        }
        check(RejectedStatus(status)==ProbeReply.Echo && RejectedStatus(zero)==ProbeReply.EmptyLevel &&
            RejectedStatus(Change(sonix,32,0))==ProbeReply.InvalidChecksum &&
            RejectedStatus(Change(Change(sonix,4,101),32,134))==ProbeReply.OutOfRange,
            "共享接收器诊断区分回显、零占位、校验失败和越界，不保留原始报文");
        int exchanges = 0;
        var burst = Session(genericFe,q => {
            exchanges++;
            if (!q!.SequenceEqual(status)) throw new Exception("unexpected SONiX command");
            return [status,zero,Change(sonix,32,0),sonix];
        });
        check(exchanges==1 && burst.Single().Percent==62 &&
            Replay(genericFe,(status,zero))==null &&
            Replay(genericFe,(status,Change(sonix,4,101)))==null,
            "SONiX 同一次查询跳过回显、空状态和校验错误，继续接收有效电量，不把零占位当读数");
        var emptyInfo=Packet(33,0,0x55,0x10,0x18);
        var otherInfo=Change(info,21,3);
        check(Session(x87,q=>q!.SequenceEqual(ping) ? [emptyInfo,otherInfo,info] : throw new Exception()).Single().Percent==76 &&
            Replay(x87,(ping,otherInfo))==null && Replay(x87,(ping,Change(info,26,0)))==null &&
            Replay(x87,(ping,emptyInfo),(status,sonix))==62 &&
            Session(f87,_=>[Change(info,26,0),Change(info,26,255),info]).Single().Percent==76 &&
            Replay(f87,(hfd,emptyInfo))==null,
            "共享键盘同一次收包忽略错型号和占位页，身份不符不追加查询，空页才走既有备用路径");
        check(ak820.Port == akControl && Replay(ak820,(status,status),(hfd,mainPage),(next,endPage)) == 99 &&
            Replay(ak820,(status,zero),(hfd,mainPage),(next,endPage)) == 99 &&
            Replay(ak820,(status,sonix)) == 62 && Replay(ak820,(status,null),(hfd,mainPage),(next,mainPage)) == null &&
            Replay(ak820,(status,null),(hfd,mainPage),(next,null)) == null &&
            Replay(ak820,(status,null),(hfd,endPage)) == null,
            "AK820MAX 原始双页回放读出 99%，原查询有效即停，回显和零值改读设备信息，拒绝错页和缺页");
        byte[] Change(byte[] frame, int offset, byte value)
        {
            var copy = frame.ToArray(); copy[offset] = value; return copy;
        }
        check(UsbProfiles.Match(aula.Code,[akControl]) == null &&
            UsbProfiles.Match(aula.Code,[akControl,akPeer,akPeer]) == null &&
            UsbProfiles.Match(aula.Code,[akControl,akPeer with {Product="other"}]) == null &&
            Replay(ak820,(status,null),(hfd,Change(mainPage,15,0x39))) == null &&
            Replay(ak820,(status,null),(hfd,Change(mainPage,25,0))) == null &&
            Replay(ak820,(status,null),(hfd,Change(mainPage,26,101))) == null,
            "AK820MAX 必须匹配同机伴随接口、回包型号、无线模式和电量范围");
        var longControl = ajazz.Port with {Input=65,Output=65};
        var noise = longControl with {Path="hid&mi_04"};
        var longAjazz = Target(aula.Code,noise,longControl);
        var longRequest = Packet(65,0,0xaa,16,48,0,0,0,1);
        // Public AK980 PRO reply prefix (#966), synthetic zero padding.
        var longReply = Packet(65,Hex("00 55 10 30 00 00 00 01 00 40 00 00 0C 45 0C 39 80 01 03 FF FF 01 00 33 00 02 64 00"));
        var report = new DeviceReader.BatteryCaps {Report=0,Bits=8,Count=64};
        check(longAjazz.Port == longControl && Replay(longAjazz,(longRequest,longReply)) == 100 &&
            Replay(longAjazz,(longRequest,Change(longReply,15,0x44))) == null &&
            Replay(longAjazz,(longRequest,Change(longReply,25,0))) == null &&
            Replay(longAjazz,(longRequest,longReply[..33])) == null &&
            DeviceReader.ByteReport(report,0,65) && !DeviceReader.ByteReport(report,0,33) &&
            !DeviceReader.ByteReport(report with {Report=1},0,65) &&
            UsbProfiles.Match(aula.Code,[noise]) == null &&
            UsbProfiles.Match(aula.Code,[longControl,ajazz.Port]) == null &&
            UsbProfiles.Match(aula.Code,[longControl with {Product=""}]) == null &&
            UsbProfiles.Match(aula.Code,[longControl,noise with {Product="other"}]) == null,
            "AK980 PRO 65 字节只查 MI_03，按公开前缀读 100%，拒绝错型号、错模式、截断和重复接口");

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
        HidPort[] dragonfly = [..vgn,new("hid&mi_01",0xff01,1,0,0,8),new("hid&mi_01",0xff02,1,4,0,0)];
        dragonfly[1] = dragonfly[1] with {Product="Dragonfly F1 V2 Pro+"};
        var known = UsbProfiles.SharedInput("391D:1A37","usb:mouse",dragonfly)!;
        var df = DeviceReader.DragonflyTarget(known,dragonfly)!;
        foreach (var receiver in new[] {df,ak820})
        {
            var path = receiver with {Port=receiver.Port with {Path="wake-" + receiver.Code}};
            check(DeviceReader.CanPoll(path,0) && DeviceReader.CanPoll(path,1500),
                $"{receiver.Code} 接口打开失败不占用下一次唤醒重试");
            DeviceReader.RecordRequest(path,1500);
            check(!DeviceReader.CanPoll(path,26499) && DeviceReader.CanPoll(path,26500),
                $"{receiver.Code} 受理请求后维持 25 秒间隔");
        }
        var paired = Target(aula.Code,akControl,akPeer,new("keys",1,6,9,2,0),
            new("consumer",12,1,3,0,0),new("system",1,128,2,0,0),new("mouse",1,2,6,0,0),
            new("multi",1,14,9,0,0),new("other",0xffff,1,4,0,0),new("aux",1,6,16,0,0));
        var external = Session(paired,q=>q!.SequenceEqual(status) ? [status] :
            q.SequenceEqual(hfd) ? [endPage,mainPage] : [mainPage,endPage]).Single();
        var mixed = WidgetState.From([df.Reading(69),external,InputIdentity.BuiltIn],[]);
        check(mixed.Rows is [{Kind:DeviceKind.Mouse,Percent:69},{Kind:DeviceKind.Keyboard,Percent:99}] &&
            external.Name == akName && !external.ShowReceiver,
            "九集合键盘候选回放过滤错页，独立显示鼠标与外接键盘电量，内置键盘不遮挡");
        var field08 = new DeviceReader.BatteryCaps {Report=8,Bits=8,Count=20};
        check(!df.Passive && df.Port == dragonfly[1] && df.InputId == known.Id && DeviceReader.DragonflyField(field08,21) &&
            !DeviceReader.DragonflyField(field08 with {Report=0},21) && !DeviceReader.DragonflyField(field08 with {Count=63},21) &&
            DeviceReader.DragonflyTarget(vgnReceiver,dragonfly) == null &&
            DeviceReader.DragonflyTarget(known,dragonfly[..^1]) == null &&
            DeviceReader.DragonflyTarget(known,[..dragonfly,dragonfly[1] with {Input=64,Output=64}]) == null,
            "蜻蜓按产品名、组合接口与双向报告 08 长度选择，拒绝匿名、重复及不完整接口");
        foreach (int size in new[]{21,64})
        {
            var ports = dragonfly.ToArray();
            ports[1] = ports[1] with {Input=size,Output=size};
            var target = DeviceReader.DragonflyTarget(known,ports)!;
            var queryHello = Packet(size,8,0xfd,0,0xfa);
            var queryStatus = Packet(size,8,2,0,0,0,0xf5);
            // Synthetic, non-identifying handshake and status samples.
            var hello = Packet(size,8,0xfd,0,1,2,3,4,5,6,0,1,0,14,0xd6);
            byte[] ReplyStatus(byte level, byte flags=0, byte connected=1)
            {
                var frame = Packet(size,8,2,0,flags,4,0,connected,level);
                frame[9]=(byte)(255-(frame.Sum(x=>(int)x)&255));
                return frame;
            }
            int? ReadStatus(byte[]? reply) => Replay(target,(queryHello,hello),(queryStatus,reply));
            var bad = ReplyStatus(69); bad[9]++;
            var invalid = hello.ToArray(); invalid[13]++;
            var echo = queryHello.ToArray();
            var shortSize = hello.ToArray(); shortSize[12]=9; shortSize[13]+=5;
            check(target.Port == ports[1] && DeviceReader.DragonflyField(field08 with {Count=(ushort)(size-1)},size) &&
                ReadStatus(Packet(size,8,2,0,0,4,0,1,0x45,0,0xab)) == 69 && ReadStatus(ReplyStatus(0x80|46)) == 46 &&
                Replay(target,(queryHello,invalid)) == null && Replay(target,(queryHello,null)) == null &&
                Replay(target,(queryHello,echo)) == null && Replay(target,(queryHello,shortSize)) == null,
                $"V HUB 蜻蜓 {size} 字节按本接口长度握手，确认有效回复后才查电量");
            check(ReadStatus(ReplyStatus(0)) == null && ReadStatus(ReplyStatus(101)) == null &&
                ReadStatus(ReplyStatus(69,16)) == null && ReadStatus(bad) == null &&
                ReadStatus(ReplyStatus(69)[..^1]) == null && ReadStatus(null) == null &&
                ReadStatus(ReplyStatus(69,0,0)) == null && ReadStatus(queryStatus) == null,
                $"V HUB 蜻蜓 {size} 字节拒绝离线、越界、长帧、截断、回显及损坏的状态");
        }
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
        var zh = UiText.For(Language.Chinese);
        var en = UiText.For(Language.English);
        const string id98 = @"usb:USB\VID_1A2C&PID_7FFF\sample";
        var generic = UsbProfiles.SharedInput("1A2C:7FFF",id98,s98)!;
        var named = UsbProfiles.SharedInput("1A2C:7FFF",id98,[s98[0] with {Product="AULA-S98"},..s98[1..]])!;
        check(zh.ConnectionLabel(generic) == "接收器已连接" && zh.Description(generic).Contains("若为狼蛛") &&
            named.Name == "AULA S98" && zh.Description(named).Contains("F1–F10") &&
            en.ConnectionLabel(named)!.Contains("Fn+B") && !zh.Description(named with {Percent=37}).Contains("Fn+B"),
            "S98 接收器提示键盘电量灯，共享编号不认定型号，有读数优先显示");
        var s100 = UsbProfiles.SharedInput("1A2C:7FFF",id98,[s98[0] with {Product="AULA-S100"},..s98[1..]])!;
        var uncertain = UsbProfiles.SharedInput("1A2C:7FFF",id98,[s98[0] with {Product="AULA-S100"},
            s98[1] with {Product="AULA S98"},..s98[2..]])!;
        check(s100.Name=="AULA S100" && s100.ShowReceiver && !s100.HasReading && uncertain.Name=="" &&
            zh.Description(s100).Contains("蓝牙") && !zh.Description(s100).Contains("Fn+B") &&
            !en.Description(s100 with {Percent=71}).Contains("Bluetooth") &&
            generic.Name=="" && en.Description(generic).Contains("S100") &&
            FeedbackReport.Build([s100],[]).Contains("model=AULA S100"),
            "S100 精确名称才标型号，共享或冲突名称不猜，2.4G 无读数时给出蓝牙提示");
        var s100Bt = new BluetoothReadings();
        for (int i=1;i<=3;i++)
            s100Bt.Observe("slot"+i,@"BTHLE\DEV_"+i.ToString("X12"),DeviceKind.Keyboard,"AULA-S100_"+i,i==3?0:null);
        s100Bt.Observe("pro",@"BTHLE\DEV_000000000004",DeviceKind.Keyboard,"AULA-S100Pro",null);
        s100Bt.Observe("wrong",@"BTHLE\DEV_000000000005",DeviceKind.Mouse,"AULA-S100_1",null);
        var sameAddress = HeadsetReader.ConnectedDevice(new(){Name="AULA-S100_1",Address=1,Connected=1})!;
        List<BatteryDevice> linked = [sameAddress,s100];
        s100Bt.Apply(linked);
        var readAddresses = new List<ulong>();
        BluetoothBatteryService.Fill(linked,s100Bt.MissingBatteries(),(address,model)=>{
            if(model!="AULA S100") throw new Exception("Wrong model");
            readAddresses.Add(address);
            return Task.FromResult<int?>(address==1?73:42);
        }).GetAwaiter().GetResult();
        check(readAddresses.OrderBy(x=>x).SequenceEqual(new ulong[]{1,2}) &&
            linked.Count==4 && linked[0] is {Name:"AULA S100",Percent:73,Connection:Connection.Bluetooth} &&
            linked[1]==s100 && linked.Single(d=>d.Id=="slot2") is {Name:"AULA S100",Percent:42} &&
            linked.Single(d=>d.Id=="slot3").Percent==0 &&
            InputIdentity.WirelessKeyboard("AULA-S100_4")==null &&
            InputIdentity.WirelessKeyboard("AULA-S100_1 extra")==null,
            "S100 三个蓝牙配对名按地址校验，保留系统零值，不重复显示、不回填接收器、不查询 Pro");
        var classic = HeadsetReader.ConnectedDevice(new(){Name="AULA-S98 3.0",Address=9,Connected=1})!;
        var btClassic = new BluetoothReadings();
        btClassic.Observe("bt9",@"BTHENUM\DEV_000000000009",null,"AULA-S98 3.0",37);
        List<BatteryDevice> knownBt = [classic];
        btClassic.Apply(knownBt);
        check(knownBt is [{Name:"AULA S98",Kind:DeviceKind.Keyboard,Percent:37}] &&
            InputIdentity.WirelessKeyboard("AULA-S98Pro-1") == null &&
            InputIdentity.WirelessKeyboard("AULA-S98 5.2 extra") == null,
            "按原厂 3.0 配对名关联 Windows 电量，不匹配 S98 Pro 或相似名称");
        var bt = new BluetoothReadings();
        bt.Observe("a",@"BTHLE\DEV_000000000001",DeviceKind.Keyboard,"AULA-S98 5.2",null);
        bt.Observe("b",@"BTHLE\DEV_000000000002",DeviceKind.Keyboard,"AULA S98",0);
        bt.Observe("c",@"BTHLE\DEV_000000000003",null,"S98",null);
        bt.Observe("d",@"BTHENUM\DEV_000000000004",null,"AULA S98",null);
        bt.Observe("e",@"BTHLE\DEV_000000000005",null,"AULA S98",null);
        bt.Observe("e",@"BTHLE\DEV_000000000006",null,"AULA S98",null);
        var devices = new List<BatteryDevice>();
        bt.Apply(devices);
        BluetoothBatteryService.Fill(devices,bt.MissingBatteries(),(address,model) =>
            address == 1 ? Task.FromResult(BluetoothBatteryService.Parse([53])) : throw new Exception()).GetAwaiter().GetResult();
        check(devices is [{Percent:0},{Id:"a",Percent:53,Connection:Connection.Bluetooth}] &&
            BluetoothBatteryService.Parse([0]) == 0 && BluetoothBatteryService.Parse([100]) == 100 &&
            BluetoothBatteryService.Parse([101]) == null && BluetoothBatteryService.Parse([52,0]) == null,
            "S98 仅在明确的低功耗蓝牙地址缺少属性时补读标准服务，保留真实零值并拒绝混合身份");

        var sources = new BluetoothReadings();
        sources.Observe("v",@"BTHLE\DEV_000000000010",null,"V83P-1",97);
        sources.Observe("s",@"BTHLE\DEV_000000000011",DeviceKind.Keyboard,"AULA-S98 5.2",null,systemLevel:0);
        sources.Observe("s2",@"BTHLE\DEV_000000000012",DeviceKind.Keyboard,"AULA-S100_1",null,systemLevel:45);
        sources.Observe("s2","service",null,"",72);
        sources.Observe("device",@"BTHLE\DEV_000000000013",DeviceKind.Keyboard,"",null,systemLevel:60);
        sources.Observe("device","service",null,"",null,systemLevel:41);
        sources.Observe("mixed",@"BTHLE\DEV_000000000014",DeviceKind.Keyboard,"AULA-S98",79);
        sources.Observe("mixed",@"BTHLE\DEV_000000000015",DeviceKind.Keyboard,"AULA-S98",null);
        sources.Observe("conflict",@"BTHLE\DEV_000000000016",DeviceKind.Keyboard,"AULA-S98",33);
        sources.Observe("conflict","other",null,"",41);
        List<BatteryDevice> reported = [InputIdentity.BuiltIn];
        sources.Apply(reported);
        check(reported.Count==4 && reported.Single(d=>d.Id=="v") is {Kind:DeviceKind.Keyboard,Percent:97} &&
            InputIdentity.BluetoothKeyboard("V83P-3")=="V83P" && InputIdentity.BluetoothKeyboard("V83P-4")==null &&
            InputIdentity.WirelessKeyboard("V83P-1")==null && reported.Single(d=>d.Id=="s2").Percent==72 &&
            WidgetState.From(reported.ToArray(),[]).Rows[1] is {Id:"s",Percent:0} && !sources.MissingBatteries().Any(),
            "蓝牙 V83P 的公开 97% 示例与模拟狼蛛系统电量，保留真实零、优先专用属性并拒绝地址或读数冲突");
        var wireless = new BluetoothReadings();
        wireless.Observe("7",@"BTHLE\DEV_000000000007",null,"AULA-G7",null);
        wireless.Observe("2",@"BTHLE\DEV_000000000002",null,"HECATE G2 Wireless 7.1",null);
        wireless.Observe("pro",@"BTHLE\DEV_000000000003",null,"AULA-G7 Pro",null);
        wireless.Observe("gs",@"BTHLE\DEV_000000000004",null,"HECATE G2 S",null);
        var bt7 = HeadsetReader.ConnectedDevice(new(){Name="AULA-G7",Address=7,Connected=1})!;
        List<BatteryDevice> audioRows = [bt7];
        BluetoothBatteryService.Fill(audioRows,wireless.MissingBatteries(),(address,model) =>
            Task.FromResult<int?>((address,model) switch {
                (7,"AULA-G7")=>65,(2,"HECATE G2 Wireless 7.1")=>0,_=>throw new Exception("Unexpected model")
            })).GetAwaiter().GetResult();
        check(audioRows is [{Kind:DeviceKind.Earbuds,Percent:65},{Kind:DeviceKind.Earbuds,Percent:0}] &&
            !audioRows.Any(G2Battery.Eligible),"G7 与 G2 7.1 按蓝牙地址补查标准电池，不重复添加或误读相似型号");
        var preview = FeedbackReport.Build([..audioRows,new("headset:private","AULA-G7 Alice",DeviceKind.Earbuds,50)],[]);
        check(preview.Contains("model=AULA-G7") && preview.Contains("model=HECATE G2 Wireless 7.1") &&
            !preview.Contains("Alice") && !preview.Contains("private") && !preview.Contains("headset:"),
            "蓝牙耳机预览只返回精确匹配的固定型号，拒绝相似名称和地址");
        var macroBt = new BluetoothReadings();
        macroBt.Observe("k",@"BTHLE\DEV_00000000000A",DeviceKind.Keyboard,"AULA-S100_2",null,true);
        macroBt.Observe("k","f1",DeviceKind.Mouse,"",null);
        macroBt.Observe("k","f2",DeviceKind.Keyboard,"",null);
        check(macroBt.MissingBatteries().Single().Address==10,"Windows 确认键盘类别的狼蛛蓝牙设备不因额外鼠标集合漏查标准服务");
        CheckBleKeyboardNodes(check);
    }

    static void CheckBleKeyboardNodes(Action<bool,string> check)
    {
        const string root = @"BTHLE\DEV_000000000021\fixture";
        const string service = @"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&020001_PID&0001_REV&0001_000000000021\fixture";
        var container = Guid.NewGuid();
        string key = "bluetooth:" + container;
        string other = root.Replace("0021","0022");
        string Resolve(string path) => DeviceReader.BluetoothKey(path,Guid.Empty,()=>(root,container));
        check(Resolve(service)==key && DeviceReader.BluetoothKey(service,Guid.Empty,()=>(root,Guid.Empty))==root &&
            DeviceReader.BluetoothKey(service,container,()=>throw new Exception())==key &&
            DeviceReader.BluetoothKey(service,Guid.Empty,()=>(other,container))==service &&
            DeviceReader.BluetoothKey(service,Guid.Empty,()=>null)==service,
            "蓝牙电池服务缺容器时要求物理父节点地址一致，已有容器不跨设备回填");
        check(new[]{service.Replace("180F","1812"),service.Replace("0021","0000"),
            service.Replace("0021","0022"),service.Replace("fixture",@"fixture\000000000021"),
            service.Replace("BTHLEDEVICE","USB")}.All(id=>Resolve(id)==id),
            "非电池服务、错地址、空地址和混入其他节点的后缀不能关联电量");
        foreach (bool reverse in new[]{false,true})
        {
            var scan = new BluetoothReadings();
            void Service() => scan.Observe(Resolve(service),service,null,"",0);
            if (reverse) Service();
            scan.Observe(key,root,DeviceKind.Mouse,"BT5.0 KB",null);
            scan.Observe(key,root,DeviceKind.Keyboard,"BT5.0 KB",null);
            if (!reverse) Service();
            scan.Observe("other",other,null,"BT5.0 KB",63);
            scan.Observe("custom",root.Replace("0021","0023"),null,"BT5.0 KB Alice",80);
            scan.Observe("blank",root.Replace("0021","0024"),null,"BT5.0 KB",null);
            List<BatteryDevice> rows = [InputIdentity.BuiltIn];
            scan.Apply(rows);
            var report = FeedbackReport.Build(rows.ToArray(),[]);
            check(rows.Count==3 && rows.Single(d=>d.Id=="other") is {Kind:DeviceKind.Keyboard,Percent:63} &&
                WidgetState.From(rows.ToArray(),[]).Rows[1] is {Kind:DeviceKind.Keyboard,Percent:0} &&
                !scan.MissingBatteries().Any() && !report.Contains("BT5.0 KB") && !report.Contains("fixture") &&
                !report.Contains("Alice") && !report.Contains("000000000021") && !report.Contains(container.ToString()),
                "同名蓝牙键盘按父设备合并，保留零值，不按别名发命令或泄露地址，反向枚举="+reverse);
        }
        var mouseOnly = new BluetoothReadings();
        mouseOnly.Observe("mouse",root,DeviceKind.Mouse,"BT5.0 KB",41,true);
        var mouseRows = new List<BatteryDevice>();
        mouseOnly.Apply(mouseRows);
        check(mouseRows is [{Kind:DeviceKind.Mouse,Percent:41}],"明确的系统鼠标类别优先于通用蓝牙名称");
        var receiver = new BatteryDevice(@"usb:USB\VID_25A7&PID_FA70\fixture","",DeviceKind.Keyboard,null,
            Connection.Receiver,ShowReceiver:true);
        var zh=UiText.For(Language.Chinese);
        check(zh.Description(receiver).Contains("若键盘支持蓝牙") &&
            UiText.For(Language.English).Description(receiver).Contains("Bluetooth") &&
            !zh.Description(receiver,25).Contains("蓝牙") && !zh.Description(receiver with {Percent=0}).Contains("蓝牙") &&
            !zh.Description(receiver with {Id="other"}).Contains("蓝牙"),
            "FA70 仅在无读数且无历史值时提示可选蓝牙路径，不把其他接收器当作同型号");
    }
}
