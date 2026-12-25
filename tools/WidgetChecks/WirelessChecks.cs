using DenoBattery;
using System.Text;
using System.Runtime.InteropServices;

static partial class UsbChecks
{
    // Feed successive input reports through the production predicate, including
    // multi-report bursts. Each exchange must reject truncated packets.
    static BatteryDevice[] Session(UsbTarget d, Func<byte[]?,byte[][]> reply, List<byte[]>? writes = null,
        ProbeObservation? observation = null)
    {
        Task<byte[]?> Send(byte[]? q, Func<byte[],bool> match, int timeout)
        {
            if (timeout <= 0 || match([]) || match([0])) throw new Exception("Short report " + d.Code);
            if (q != null && q.Length != (d.Feature ? d.Port.Feature : d.Port.Output))
                throw new Exception("Bad request length " + d.Code);
            foreach (var b in reply(q))
                if (observation?.Match(b,match,d) ?? match(b)) return Task.FromResult<byte[]?>(b);
            return Task.FromResult<byte[]?>(null);
        }
        Task<bool> Write(byte[] q)
        {
            if (d.Feature || q.Length != d.Port.Output) throw new Exception("Unexpected write " + d.Code);
            writes?.Add(q);
            return Task.FromResult(true);
        }
        return UsbQueries.ReadWireless(d,Send,Write).GetAwaiter().GetResult();
    }

    static void Wireless(Action<bool,string> check)
    {
        var cap = new DeviceReader.BatteryCaps { Page=6, Usage=32, Bits=8, Count=1, Absolute=1, Max=100 };
        check(Marshal.SizeOf<DeviceReader.BatteryCaps>() == 72 && cap.Percent(87) == 87 && cap.Percent(101) == null &&
            (cap with { Count=2 }).Percent(50) == null && (cap with { Usage=33 }).Percent(50) == null &&
            (cap with { Page=133, Usage=102, Max=255 }).Percent(128) == 50 &&
            !DeviceReader.StandardCollection(1,6,DeviceKind.Mouse) && !DeviceReader.StandardCollection(1,2,DeviceKind.Keyboard),
            "标准 HID 电量仅接受键鼠对应的单值字段，拒绝越界及错误用法");
        var v4 = Port(12,1,0,91);
        var req = Packet(91,0,0,31,0,0,0,2,7,128);
        req[89] = 133;
        // MyFinder #3335 gives the V4 collection and displayed level. The raw value is simulated.
        var answer = Packet(91,0,2,31,0,0,0,2,7,128,0,100);
        answer[89] = 133 ^ 100;
        check(Replay(Target("1532:00E6", v4),(req,answer)) == 39 &&
            UsbProfiles.Match("1532:00C1",[v4]) == null && UsbProfiles.Match("1532:00E6",[v4,v4]) == null &&
            UsbProfiles.Match("1532:00E6",[v4 with {Path="hid&mi_00"}]) == null,
            "Viper V4 Pro 的 MI_03 接口与 39% 模拟值，旧款和重复接口不混用");
        check(Replay(Target("373B:1154",Port(0xff05,1,64)),(Packet(64,8,125,114,2,0,0,7,1),
            Packet(64,8,114,0,0,0,7,1,71))) == 71, "ATK Zero 插线使用独立目标地址");
        var nano = Target("373B:1178", Port(0xff10,1,16,9));
        check(nano.Listener == nano.Port && Replay(nano,(Packet(9,0,130),Packet(16,130,0,0,0,0,0,0,0,193,1))) == 65 &&
            Replay(nano,(Packet(9,0,130),Packet(16,130,0,0,0,0,0,0,0,193,0))) == null,"ATK 8K Nano 忽略离线电量");
        var msi = Target("0DB0:0D3C",Port(0xff00,1,65) with {Path="hid&mi_01"});
        check(Replay(msi,(Packet(65,0,15,32),Packet(65,Hex("00 0F 20 00 00 23 05 7A 91 00 00 00 00 05 80 56")))) == 86,
            "MSI GM31 公开状态数据为 86%");
        var hs = Target("1EA7:0066", Port(0xffb5,1,8));
        var status01 = Packet(8,0xb5,1);
        check(Session(hs, q => q != null && q.SequenceEqual(status01) ? [
                Hex("B5 05 94 04 35 09 14 38"), Hex("B5 67 01 00 00 00 00 40"), q,
                Hex("B5 01 01 38 35 09 14 38")] : []).Single().Percent == 56 &&
            Replay(hs,(status01,Hex("B5 01 01 14 35 09 40 38"))) == 20 &&
            Replay(hs,(status01,Hex("B5 01 01 E4 00 00 00 00"))) == 100 &&
            hs.Reading(null).Id != hs.Port.Path && hs.Reading(null).Id == hs.Reading(20).Id,
            "HS6209 忽略连接标志、心跳和旧缓存，仍可读取真实的 20%、56% 和 100%");
        check(new[] { "B5 05 94 04 35 09 40 38", "B5 01 00 14 00 00 00 00",
            "B5 01 01 00 00 00 00 00", "B5 01 01 65 00 00 00 00", "B5 01 01 14" }
                .All(x => Replay(hs,(status01,Hex(x))) == null) &&
            Replay(hs,(status01,null)) == null && UsbProfiles.Match(hs.Code,[hs.Port,hs.Port]) == null &&
            UsbProfiles.Match(hs.Code,[hs.Port with { Page=0xffbc }]) == null &&
            Target("32C2:0018",hs.Port).Profile.Protocol == BatteryProtocol.Hs6209,
            "HS6209 拒绝旧帧、无响应、离线、越界、短包和不唯一接口");
        var wl = Target("36A7:A868",Port(0xffff,0,0,65));
        var ping = Packet(65,0,0,0,2,2,0,131);
        check(Replay(wl,(ping,Packet(65,0,161,0,2,2,0,131,0,72))) == 72 &&
            Replay(wl,(ping,Packet(65,0,160,0,2,2,0,131,0,72))) == null &&
            Replay(wl,(ping,ping)) == null && UsbProfiles.Match("36A7:A868",[Port(1,2,0,65)]) == null,
            "WLMouse 拒绝休眠、请求回显和普通鼠标接口");
        var aero = Target("1038:1878",Port(0xffc0,1,65));
        var step = Session(aero,q => [Packet(65,0,210,0x8b)]).Single();
        check(step.Estimated && step.Percent == 50 && step.Level(50) == "~50%" &&
            Session(aero,q => [Packet(65,0,210,22)]).Single().Percent == null &&
            Session(Target("1038:1890",aero.Port),q => [Packet(65,0,210,1,79)]).Single() is {Percent:79, Estimated:false},
            "Aerox 分辨档位和直接百分比，估算值标注波浪号");
        check(Replay(Target("1038:1830",aero.Port),(Packet(65,0,170,1),Packet(65,0,58,0,0))) == 58 &&
            Replay(Target("1038:2232",aero.Port),(Packet(65,0,176),Packet(65,0,176,1,0,54))) == 54 &&
            Replay(Target("1038:2202",aero.Port),(Packet(65,0,176),Packet(65,0,176,1,3,0))) == null,
            "Rival、Nova 5 直接读数，Nova 7 断线时抛弃旧值");
        var cloud = Target("03F0:0FCC",Port(0xff13,1,62));
        check(Replay(cloud,(Packet(62,102,130),Packet(62,102,130,0))) == null &&
            Replay(cloud,(Packet(62,102,130),Packet(62,102,130,1)),
                (Packet(62,102,137),Packet(62,102,137,15,20,52))) == 52 &&
            Replay(Target("03F0:06BE", Port(448,1,64)),(Packet(64,12,2,3,1,0,2),Packet(64,12,2,3,1,0,2,2)),
                (Packet(64,12,2,3,1,0,6),Packet(64,12,2,3,1,0,6,80))) == 80, "HyperX 两种协议均先确认连接");
        check(Replay(Target("35D8:0133",Port(12,1,64)),(Packet(64,75,128,39),Packet(64,75,128,39,6,0,0,0,0,1,50))) == 50 &&
            Replay(Target("3837:6011",Port(0xff07,0x222,64)),(Packet(64,85,170,1,0,1,0,1,11),
                Packet(64,85,170,1,0,3,0,1,11,1,208))) == 80, "水月雨 GM01 Pro 和迈从 V9 Pro 2 电量及充电位");
        check(Replay(Target("260D:0042",Port(12,1,0,65)),(Packet(65,10,0,6,0,160),Packet(65,10,2,0,0,160,0,0,1,1,0,70)),
            (Packet(65,10,16,4,7,128),Packet(65,10,18,0,7,128,0,0,1,3,4))) == 75, "达尔优核对配对型号后读取对应槽位");
        var ev = Target("320F:5088",Port(0xff1c,146,32,0,"VGN VXE75 2.4G Dongle"));
        check(UsbProfiles.Match(ev.Code,[ev.Port with {Product="Other"}]) == null &&
            Session(ev,q => [Packet(32,4,q![1],0,26,6,0,0,0,93,0)]).Single().Percent == 93,
            "共用 Evision 接收器核对产品名和序列号");
        var atkPort = Port(0xff1c,0x92,64,0,"ATK V75K 2.4G Dongle");
        var other = Port(0xffef,0,64);
        var keys = new HidPort("keyboard",1,6,9,2,65);
        var v75k = Target("320F:5088",other,keys,atkPort);
        check(v75k.Port == atkPort && v75k.Reading(null).Name == "ATK V75K" &&
            Session(v75k,q => q != null && q.SequenceEqual(Packet(64,4,q[1],0,26,0)) ? [
                Packet(64,4,0,0,26,0,0,0,0,24), Packet(64,4,q[1],0,26,0,0,0,255,23),
                Packet(64,4,q[1],0,26,0,0,0,0,78,1)] : []).Single().Percent == 78 &&
            UsbProfiles.Match(v75k.Code,[other,keys,atkPort,atkPort]) == null &&
            UsbProfiles.Match(v75k.Code,[other,keys,atkPort with { Product="Other" }]) == null &&
            UsbProfiles.Match(v75k.Code,[atkPort with { Product="" }]) == null &&
            Target(v75k.Code,other,keys,atkPort with { Product="" }).Profile.Model == "",
            "V75K 仅查询 64 字节 FF1C，验证序号和拒绝码，无名称时须同时匹配两组辅助接口");
        var generic = Target(v75k.Code,atkPort with { Product="Wireless Gaming Keyboard" });
        var plain = Packet(64,4,0,0,26,6);
        check(Replay(generic,(plain,null),(plain,Packet(64,4,0,0,26,6,0,0,0,86))) == 86 &&
            Replay(generic,(plain,plain)) == null, "64 字节通用键盘短窗口内重试，回放 86%，拒绝回显");
        var sora = Target("1915:AE1C",Port(0xffa0,1,0,32));
        check(Replay(sora,(Packet(32,5,21,0,0,1),Packet(32,5,21,0,0,0,0,0,0,0,0,0,0,1))) == 100 &&
            Replay(sora,(Packet(32,5,21,0,0,1),Packet(32,5,21,0,0,0,0,0,0,0,90))) == null,
            "Sora V2 只在有连接时处理满电特殊值");
        var jabra = Target("0B0E:2E51",Port(0xff00,5,64));
        check(Session(jabra,q => [Packet(64,5,0,4,q![3],200,18,2,1,82)]).Single().Percent == 82 &&
            Session(jabra,q => [Packet(64,5,0,4,q![3],198,254,243)]).Single().Percent == null, "Jabra Link 390 不把离线应答当电量");
        LogitechChecks(check);
        MultiFrame(check);
        AdditionalReports(check);
    }

    static void AdditionalReports(Action<bool,string> check)
    {
        var dart = Target("0951:16E1",Port(0xff00,1,65) with { Path = "hid&mi_02" });
        check(Replay(dart,(Packet(65,0,81),Packet(65,0,81,0,0,3,69,0))) == 69 &&
            Replay(dart,(Packet(65,0,81),Packet(65,0,81,0,2,236,5))) == null,
            "HyperX Pulsefire Dart 识别公开 69% 帧，拒绝休眠帧的假低电量");
        var stinger = Target("0951:1713",Port(0xff00,1,0,32));
        var state = Packet(32,255,12,5,0,0,0,0,0,0,0,0,1,14);
        check(Session(stinger,q => q![5] == 0 ? [state] : [state,Packet(32,255,18,5,0,0,0,0,0,0,3,0,201,14)])
            .Single() is {Percent:50,Estimated:true}, "Cloud Stinger 忽略残留的连接帧，再读电压");
        check(Replay(Target("03F0:0696",Port(0xff90,0x303,64)),
            (Packet(64,6,255,187,2),Packet(64,6,255,187,2,0,0,0,65))) == 65 &&
            Replay(Target("03F0:098D",Port(0xff00,1,64)),(Packet(64,33,187,3),Packet(64,33,187,3,0)),
            (Packet(64,33,187,11),Packet(64,33,187,11,68))) == 68, "Cloud II 和 Cloud Alpha 分别使用专属指令");
        check(Replay(Target("1038:1260",Port(0xff43,0x202,64)),(Packet(64,6,24),Packet(64,6,24,43))) == 43 &&
            Replay(Target("1038:225D",Port(0xff00,1,64) with {Path="hid&mi_04"}),
                (Packet(64,6,176),Packet(64,6,176,0,0,0,0,4))) == 50 &&
            Replay(Target("1B1C:0A14",Port(0xffc5,1,64)),(Packet(64,201,100),Packet(64,201,100,208,0,4))) == 80,
            "Arctis、Nova Pro 基站和 VOID 解析独立电量字段");
        check(Replay(Target("093A:EB01",Port(0xff01,1,0,16)),(Packet(16,6,19,0,0,1),Packet(16,6,19,0,0,0,0,0,0,1)),
            (Packet(16,6,18,0,0,1),Packet(16,6,18,0,0,0,0,0,0,45))) == 45 &&
            Session(Target("248A:5B2F",Port(0xff00,1,0,33)),q =>
            [Packet(33,12,1,32,0,q![4],0,1,0,77,56,48,50,0,0,0,0,0,0,54,0)]).Single().Percent == 54 &&
            Replay(Target("372E:1019",Port(0xff00,1,0,64)),(Packet(64,3,34,80,0,2,79,129),Packet(64,3,80,0,1,2,1,69))) == 69,
            "Ninjutso Ten、Delux M800 和 RK M3 的 Feature 查询");
        var frame = Packet(33,0,48,0,1,0,77,49,51,55,0,0,0,0,0,58,1);
        frame[32] = (byte)frame.Skip(5).Sum(b => (int)b);
        var aula = Target("089D:062F",Port(0xff02,0,33));
        var ok = Replay(aula,(Packet(33,0,48,0,1),frame));
        frame[32]++;
        check(ok == 58 && Replay(aula,(Packet(33,0,48,0,1),frame)) == null,"狼蛛 SC580 拒绝损坏的状态页");
        var black = Target("1532:0577", Port(0xff00,1,64) with { Path="hid&mi_05" });
        List<byte[]> init = [];
        check(Session(black,q => [Packet(64,2,2,96,0,0,0,6,0,128,128,33,1,2,55)],init).Single().Percent == 55 &&
            init.Count == 3 && init.All(b => b.Take(63).Aggregate(0,(v,x) => v^x)==0),
            "黑鲨 V3 Pro 握手包校验、查询应答和电量位置");
    }

    static void LogitechChecks(Action<bool,string> check)
    {
        check(HidPlus.Voltage(3811,0) == 50 && HidPlus.Voltage(4100,128) == null && HidPlus.Voltage(4200,129) == 100 &&
            HidPlus.Voltage(5000,0) == null, "罗技电压曲线区分放电、外接供电、充满和错误读数");
        var receiver = Target("046D:C52B",Port(0xff00,2,20),Port(0xff00,1,7));
        Task<byte[]?> Long(byte[]? request, Func<byte[],bool> accept,int timeout)
        {
            var b = Packet(20,17,255,131,181,32,0,0,66,23,0,0,2);
            return Task.FromResult(request![2] == 131 && accept(b) ? b : null);
        }
        Task<byte[]?> Short(byte[]? q, Func<byte[],bool> accept,int timeout)
        {
            byte[] b = q![2] == 0 ? [16,1,143,0,29,1,0] : [16,1,129,7,5,0,0];
            return Task.FromResult(accept(b) ? b : null);
        }
        var older = HidPlus.Read(receiver,Long,Short).GetAwaiter().GetResult();
        check(receiver.ShortPort != null && older.Length == 1 && older[0] is {Kind:DeviceKind.Mouse,Percent:50,Estimated:true},
            "罗技旧版短报告须匹配槽位及明确的协议错误，再读配对和档位");
        var g735 = Target("046D:0AD8",Port(0xff03,1,271));
        check(Session(g735,q => [Packet(271,242,0,0,12,30,130,64,0,0,242,0,32,0,0,0,0,q![16],11,
            q[16] == 0 ? (byte)2 : (byte)41)]).Single().Percent == 41, "G735 先查询功能索引再读取电量");
        var headset = Target("046D:0B18", Port(0xffa0,1,64));
        check(Replay(headset,(Packet(64,80,35,5,0,0,1,0,3),Packet(64,80,35,4,0,0,1,7)),
            (Packet(64,80,35,10,0,7,17,0,5,0,0,1,1,4),Packet(64,80,35,9,0,7,16,0,4,0,0,1,3)),
            (Packet(64,80,35,8,0,7,17,0,3,0,3,1),Packet(64,80,35,11,0,7,16,0,6,0,3,1,60,0,1))) == 60,
            "Centurion 分别解析接收器桥接和耳机电量功能");
    }

    static void MultiFrame(Action<bool,string> check)
    {
        var shark = Target("1532:0555",Port(0xff00,1,64) with {Path="hid#vid_1532&pid_0555&mi_03"});
        var writes = new List<byte[]>();
        var nothing = Session(shark,q => [],writes).Single();
        check(nothing.Percent == null && writes.Count == 3 && writes[0][11] == 1 && writes[2][11] == 0 &&
            DeviceReader.CanPoll(shark,0) && !DeviceReader.CanPoll(shark,299999) && DeviceReader.CanPoll(shark,300000),
            "黑鲨超时也退出远程查询，并限制手动刷新频率");
        var history = new ReadingHistory();
        history.Merge([shark.Reading(67)],0);
        check(history.Merge([nothing],100000).Single() is {Percent:67,Online:false} &&
            history.Merge([nothing],300000).Single().Percent == null, "耳机接收器不会无限保留离线电量");
        var blackX = Target("1532:057D",Port(0xff00,1,0,64) with {Path="hid&mi_00"});
        check(Session(blackX,q =>
        {
            var b = (byte[])q!.Clone();
            b[1] = 2; b[10] = 68; b[62] ^= 68;
            return [q,b];
        }).Single().Percent == 68, "BlackShark V3 X 核对事务号、状态和校验");
        var avion = Target("1532:0536",Port(0xff00,1,0,64));
        check(Replay(avion,(Packet(64,255,10,0,253,4,18,241,2,5),Packet(64,255,15,5,254,18,4,31,8,5,0,0,3,15,1,43))) == 43,
            "Barracuda X 2021 验证回复头及电压字段");
        var fm = Target("361D:0100",Port(0xff00,1,64));
        var voltage = Packet(64,5,4,5,2,40,15);
        check(Session(fm,q => [voltage]).Single() is {Percent:50,Estimated:true} &&
            Session(fm,q => [voltage,Packet(64,5,5,38,3,48,40,15)]).Single() is {Percent:48,Estimated:false} &&
            Session(fm,q => [voltage,Packet(64,5,3,36,1,0)]).Single().Percent == null,
            "Finalmouse 多包优先取直接读数，最后的断线通知覆盖旧电压");
        var corsair = Target("1B1C:1BDC",Port(0xff42,1,65));
        check(Session(corsair,q => q![4] switch
        {
            54 => [Packet(65,0,2,0,2,0,2)],
            18 => [Packet(65,0,2,1,2,0,126,27)],
            15 => [Packet(65,0,2,1,2,0,238,2)],
            _ => []
        }).Single() is {Kind:DeviceKind.Mouse,Percent:75}, "海盗船只读取已连接并识别的独立子设备");
        var hero = Target("372E:106C",Port(0xff60,0x61,20));
        int part = 0;
        writes.Clear();
        check(Session(hero,q =>
        {
            byte[] b;
            if (q != null)
            {
                b = Packet(20,9,102,q[2],q[3],(byte)(q[4] & 128));
                b[5] = (byte)b.Skip(1).Sum(x => (int)x);
            }
            else
            {
                part++;
                b = Packet(20,9,102,5,(byte)part,(byte)(part == 5 ? 7 : 14),135);
                b[11] = 71;
                b[19] = (byte)b.Skip(1).Sum(x => (int)x);
            }
            return [b];
        },writes).Single().Percent == 71 && writes.Count == 5, "狼蛛 HERO 68 Air 分片、确认和尾包");
        var rawm = Target("1915:2346",Port(0xff00,1,65));
        byte[][] Stream(bool radio)
        {
            var json = Encoding.UTF8.GetBytes(radio ? "{\"battery\":62}" : "{\"battery\":99}");
            byte[] data = [255,255,255,255,2,(byte)(json.Length+2),..json];
            byte[] Part(byte[] part) => Packet(65,[0,..(radio ? new byte[]{192} : Array.Empty<byte>()),(byte)(128|part.Length),..part]);
            return [Part(data[..8]),Part(data[8..])];
        }
        check(Session(rawm,q => Stream(q![1] == 192)).Single().Percent == 62 &&
            Session(rawm,q => Stream(false)).Single().Percent == null,
            "RAWM 分片重组并隔离鼠标和接收器两条数据流");
    }
}
