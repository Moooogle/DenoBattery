using DenoBattery;
using System.Text;

static partial class UsbChecks
{
    static HidPort Port(int page, int usage, int io = 0, int feature = 0, string product = "") =>
        new(@"HID#test&MI_03", page, usage, io, io, feature, product);
    static byte[] Packet(int size, params byte[] bytes)
    {
        var b = new byte[size];
        bytes.CopyTo(b, 0);
        return b;
    }
    static byte[] Hex(string value) => Convert.FromHexString(value.Replace(" ", ""));
    static UsbTarget Target(string code, params HidPort[] ports) =>
        UsbProfiles.Match(code, ports) ?? throw new Exception(code + " did not match");

    // Fake only the transport. Fail if requests change, a transaction is
    // skipped, or the actual production filter rejects an expected reply.
    static int? Replay(UsbTarget target, params (byte[]? query, byte[]? reply)[] steps)
    {
        int count = 0;
        Task<byte[]?> Exchange(byte[]? request, Func<byte[], bool> accept, int timeout)
        {
            var step = steps[count++];
            if (request == null ? step.query != null : step.query == null || !request.SequenceEqual(step.query))
                throw new Exception("Request mismatch " + target.Code);
            if (timeout <= 0 || timeout > 6000 || accept([])) throw new Exception("Bad filter or timeout");
            return Task.FromResult(step.reply != null && accept(step.reply) ? step.reply : null);
        }
        int? result = UsbQueries.Poll(target, Exchange).GetAwaiter().GetResult();
        if (count != steps.Length) throw new Exception("Incorrect poll count " + target.Code);
        return result;
    }

    public static void Run(Action<bool,string> check)
    {
        string PathFor(string code) => @"\\?\hid#vid_" + code.Replace(":", "&pid_").ToLowerInvariant() + "&mi_03#test";
        check(UsbProfiles.Codes.All(code => UsbProfiles.Identify(PathFor(code)) == code &&
            UsbProfiles.Match(code, [Port(1, 2, 64), Port(1, 6, 33)]) == null) &&
            UsbProfiles.Identify("vid_373b&pid_124ff") == null &&
            UsbProfiles.Identify(PathFor("1234:5678")) == null, "全表拒绝标准鼠标、键盘接口及相似编号");
        var atk = Target("373B:124F", Port(0xff05, 1, 64));
        check(Replay(atk,(Packet(64,8,125,114,2,0,1,7,1),Packet(64,8,114,0,0,0,7,1,70))) == 70 &&
            InputIdentity.AtkPercent([9,114,0,0,0,7,1,70]) == null, "ATK Zero 原有查询及错误报告号");
        var cp = Port(0xff02, 2, 17);
        var online = Packet(17,8,3);
        online[16] = 0x4a;
        var power = Packet(17,8,4);
        power[16] = 0x49;
        var captured = Hex("08 04 00 00 00 02 5F 00 0F F0 00 00 00 00 00 00 E9");
        check(Replay(Target("3554:F527",cp),(online,null),(power,captured)) == 95,
            "Zaopin 实测帧 95%，查询顺序和校验码");
        check(Replay(Target("3554:F527",cp),(online,Hex("0803000000010000000000000000000049"))) == null,
            "离线接收器停止查询");
        foreach (var id in new[]{"3554:F55D","3554:F5D5","35BB:D3FB","260D:1154","1B1C:2B2A","3554:F512","373B:104D"})
            check(Replay(Target(id, cp),(power,captured)) == 95, id + " 共享 Compx 格式回放");
        captured[6] ^= 1;
        check(Replay(Target("373B:104D",cp),(power,captured)) == null &&
            UsbProfiles.Match("3554:F527",[cp,cp]) == null, "Compx 损坏帧及重复接口拒绝");
        var tx = Port(0xff02,2,0,17);
        var rx = Port(0xff01,0,17);
        var steps = Hex("09 04 00 00 00 02 08 00 00 00 00 00 00 00 00 00 3E");
        check(Replay(Target("25A7:FA07",tx,rx),(power,steps)) == 80 &&
            Replay(Target("25A7:FA7C",tx,rx),(power,steps)) == 8 &&
            Replay(Target("260D:1074",tx,rx),(power,steps)) == 8, "分离接口同帧按不同设备解为 80% 和 8%");
        check(UsbProfiles.Match("25A7:FA07",[tx]) == null && UsbProfiles.Match("25A7:FA07",[tx,rx,rx]) == null,
            "缺失或多余监听接口时不发送请求");
        var rapoo = Target("24AE:1417", Port(0xff00,2,19));
        check(Replay(rapoo,(null,Hex("07 20 03 20 03 20 03 01 19 00 04 84 00 17 46 00 02 03 BC"))) == 25,
            "雷柏被动接收 25%，不发命令");
        var solakaka = Target("04F3:026F", Port(10,0,32));
        check(Replay(solakaka,(null,Packet(32,4,1,0,0,61))) == 61 &&
            Replay(solakaka,(null,Packet(32,4,0,0,0,61))) == null, "Solakaka 区分在线和断连");
        var kb = Port(0xff60,0x61,33);
        var sonix = Target("05AC:024F",kb);
        var query = Packet(33,0,32,1);
        query[32] = 33;
        var keys = Packet(33,0,32,1,0,92);
        keys[32] = 125;
        check(Replay(sonix,(query,keys)) == 92 && Replay(sonix,(query,query)) == null &&
            UsbProfiles.Match("05AC:024F",[kb with {Path="hid&mi_02"}]) == null, "SONiX 92%，拒绝查询回显和错误接口");
        keys[4]++;
        check(Replay(sonix,(query,keys)) == null, "键盘校验失败保留历史值");
        var f99 = Target("05AC:024F",kb with {Product="F99 MAX Dongle"});
        var info = Packet(33,0,85,16,24,0);
        Hex("450C0A80").CopyTo(info,13);
        info[26] = 73;
        check(Replay(f99,(Packet(33,0,170,16,24),info),(Packet(33,0,170,16,24,24,0,0,1),null)) == 73,
            "共用 05AC:024F 的 F99 MAX 独立查询");
        var by = Port(0xff02,2,20);
        var g98 = Target("41E4:2004", by,Port(0xff00,1));
        var request = Packet(20,19,74,1);
        request[19] = 94;
        var full = Packet(20,19,74,1,0,2,100,1);
        check(Replay(g98,(request,full)) == 100 &&
            Replay(g98,(request,Packet(20,19,74,1,0,2,50,16))) == null &&
            UsbProfiles.Match("41E4:2004",[by]) == null, "G98 V2 拒绝插线时的固定 50% 与错误接口");
        full[19] = (byte)full.Take(19).Sum(b => (int)b);
        check(Replay(Target("258A:0233",by),(request,full)) == 100, "VGN 带校验的电量帧");
        var mon = Target("3151:4011", Port(0xffff,2,0,65));
        check(Replay(mon,(Packet(65,0,247,0,0,0,0,0,0,8),Packet(65,0,52,0,1,1,1,1))) == 52,
            "MonsGeek 保留 Windows 报告号偏移");
        var f7 = Packet(65,0,247,0,0,0,0,0,0,8);
        check(Replay(mon,(f7,Packet(65,0,52,52,0,1,1,1))) == 52 &&
            Replay(mon,(f7,Packet(65,0,1,0,0,1,1,1))) == null &&
            Replay(mon,(f7,Packet(65,0,0,0,1,1,1,1))) == null, "MonsGeek 另一种字段布局与休眠零值");
        var v9 = Target("3837:600A", Port(0xff90,1,64));
        var audio = Packet(64,85,101,1);
        check(Replay(v9,(audio,Packet(64,85,101,38,2))) == 38 &&
            Replay(v9,(audio,Packet(64,85,101,38,26))) == null && !v9.Reading(null).Online &&
            Replay(Target("38A6:0001",v9.Port),(audio,Packet(64,85,101,38,0))) == 38,
            "耳机区分放电、休眠、外接供电及空接收器");
        var l7 = Target("248A:FF4C",Port(140,1,33,1001,"L7 Mix") with { Path = "hid&mi_01" });
        var state = Packet(21,81,6);
        var frame = Hex("51 06 01 00 8A 24 4E FF 05 01 09 40 00 00 00 00 00 00 00 00 00");
        check(Replay(l7,(state,frame)) == 64 && UsbProfiles.Match("248A:FF4C",[l7.Port with {Product="Other"}]) == null,
            "机械师 L7 仅用 21 字节，签名与 64% 读数");
        var wiredL7 = Target("248A:FF4E", l7.Port with {Path="hid&mi_02"});
        check(Replay(wiredL7,(state,Hex("51 06 01 00 8A 24 4E FF 05 01 00 4A 01 00 00 00 00 00 00 00 00"))) == 74 &&
            UsbProfiles.Match("248A:FF4C",[wiredL7.Port]) == null, "L7 无线接口 1，有线接口 2");
        frame[10] = 1;
        check(Replay(l7,(state,frame)) == null,"机械师断线仍回报旧电量时拒绝刷新");
        var s9 = Target("372E:1026",Port(0xff00,1,0,64));
        check(Replay(s9,(Packet(64,3,151,80,0,0,71), Packet(64,3,80,0,1,0,1,1)),
            (Packet(64,3,34,80,0,2,79,129),Packet(64,3,80,0,11,2,1,94,33,7,1,144,101,4,165,90))) == 94,
            "EWEADN 先检测连接，再核对序列号并解析 94%");
        var haste = Target("03F0:0AB5",Port(0xff00,1,64));
        check(UsbQueries.HasteLevel("start",40,100) == null && UsbQueries.HasteLevel("start",40,6100) == 40 &&
            UsbQueries.HasteLevel("start",null,6200) == null && UsbQueries.HasteLevel("start",40,6300) == null,
            "Haste 2 唤醒时短暂的 40% 不覆盖历史");
        var link = Packet(64,82,1);
        check(Replay(haste,(link,Packet(64,83,1,0))) == null &&
            Replay(haste,(link,Packet(64,83,1,1)),(Packet(64,80,2), Packet(64,81,2,88,1))) == 88,
            "HyperX Haste 2 离线不读，在线读数");
        check(Replay(Target("03F0:028E", Port(0xff00,1,65) with {Path="&mi_02"}),
            (Packet(65,0,81), Packet(65,0,81,0,0,0,32))) == 32,"HyperX 初代无编号报告");
        var ml = Packet(64,161,2);
        ml[22] = 50;
        check(Replay(Target("369B:0024",Port(0xffa0,2,64)),(Packet(64,160,2),ml)) == 50, "雷神 NearLink 读取");
        var k7 = Target("3837:1001", Port(0xff01,1,0,65));
        var invert = Packet(21,17,249,200,199,12,40,0,0,0,0,246,174,255);
        var status = Packet(21,17,249);
        check(Replay(k7,(status,invert),(status,invert)) == 81 &&
            Replay(k7,(status,invert),(status,null)) == null, "迈从 K7 两次反码读数一致才采信");
        var modern = Target("3837:1014",Port(0xff01,1,64));
        var m = Packet(64,77,1,1,14,0,9,0,0,55,56);
        m[18] = 1; m[20] = 87;
        m[22] = m.Skip(2).Take(20).Aggregate((byte)0,(x,y)=>(byte)(x^y));
        var getInfo = Packet(64,77,1,1,0,0,9,0,0,8);
        check(Replay(modern,(getInfo,m)) == 87,"迈从新版 4D 读数");
        m[22] ^= 1;
        check(Replay(modern,(getInfo,m)) == null,"新版 4D 校验失败");
        var g3 = Target("3837:4245", Port(0xff01,16,65,0,"MCHOSE G3 V2"));
        var g3Level = Packet(65,0,170,48);
        g3Level[9]=57;
        check(Replay(g3,(Packet(65,0,85,237),Packet(65,0,170,237)),
            (Packet(65,0,85,48,165,11,46,1,1,1),g3Level)) == 57, "G3 V2 查询状态及电量");
        var cache = new ReadingHistory();
        cache.Restore(sonix.Reading(null), 74, 100);
        check(cache.Merge([sonix.Reading(null)],100).Single() is {Name:"",Percent:74,Online:false},
            "历史键盘电量不会显示成 ATK Zero 或在线");
        Razer(check);
        Wireless(check);
        Logitech(check);
    }

    static void Razer(Action<bool,string> check)
    {
        // PeriHub Windows transcript #327, 1532:00B7. Both packets include report ID 0.
        var query = Packet(91, 0, 0, 0x1f, 0, 0, 0, 2, 7, 0x80);
        query[89] = 0x85;
        var reply = Packet(91, 0, 2, 0x1f, 0, 0, 0, 2, 7, 0x80, 0, 0xea);
        reply[89] = 0x6f;
        var primary = new HidPort(@"\\?\hid#vid_1532&pid_00b7&mi_00#unit", 1, 2, 9, 0, 91);
        var secondary = primary with { Path = "hid&mi_01&col02", Feature = 0 };
        foreach (var pid in new[] { "00B7", "00BF", "00A6", "00B8", "00C1", "00DF", "00AB", "00B9" })
        {
            string code = "1532:" + pid;
            var port = primary with { Path = primary.Path.Replace("00b7", pid) };
            var target = Target(code, secondary, port);
            var fallback = InputChecks.Usb("", InputFunctions.Mouse | InputFunctions.Keyboard,
                @"USB\VID_1532&PID_" + pid + @"\unit");
            check(target.Feature && target.Port == port && target.Listener == null &&
                target.Profile.Protocol == BatteryProtocol.Razer && UsbProfiles.Identify(port.Path) == code &&
                fallback is { Connection:Connection.Dongle, Online:false } &&
                fallback.Name == target.Reading(null).Name && Replay(target, (query,reply)) == 92,
                code + " 专用接收器仅走 MI_00 Feature，回放 DeathAdder V3 Pro 92% 报文");
        }
        const string id = "1532:00B7";
        check(new[] { primary with { Feature = 90 }, primary with { Input = 8 }, primary with { Output = 1 },
                primary with { Usage = 6 }, primary with { Page = 0xff00 }, secondary with { Feature = 91 } }
                .All(p => UsbProfiles.Match(id,[p]) == null) &&
              UsbProfiles.Match(id,[primary,primary]) == null &&
              new[] { "1532:00B3","1532:00B6","1532:00C2","1532:00C3","1532:00C0","0000:00B7" }
                .All(code => UsbProfiles.Match(code,[primary]) == null),
            "雷蛇拒绝共用接收器、插线、未确认编号、错误接口、错误长度和重复集合");
        var receiver = Target(id, primary);
        byte[] Change(int index, byte value)
        {
            var copy = reply.ToArray();
            if (index is >= 3 and < 89) copy[89] ^= (byte)(copy[index] ^ value);
            copy[index] = value;
            return copy;
        }
        check(Replay(receiver,(query,Change(10,255))) == 100 &&
            Replay(receiver,(query,Change(10,51))) == 20 && Replay(receiver,(query,Change(10,1))) == 1 &&
            Replay(receiver,(query,Change(10,0))) == null && Replay(receiver,(query,null)) == null,
            "雷蛇原始电量按 255 换算，休眠零值和超时不覆盖电量");
        check(new[] { query, reply[..90], Change(0,1), Change(1,1), Change(1,3), Change(2,0x3f),
            Change(3,1), Change(5,1), Change(6,1), Change(7,0), Change(8,0x84), Change(9,1),
            Change(89,0), Change(90,1) }.All(b => Replay(receiver,(query,b)) == null),
            "雷蛇拒绝回显、短帧、忙碌、其他事务和命令、校验错误");
        var awake = receiver.Reading(92);
        var asleep = receiver.Reading(null);
        var history = new ReadingHistory();
        history.Merge([awake], 0);
        check(awake is { Online:true, Name:"Razer DeathAdder V3 Pro", Connection:Connection.Receiver } &&
              !asleep.Online && UiText.For(Language.Chinese).Description(asleep).EndsWith("等待鼠标响应") &&
              history.Merge([asleep],90000).Single() is { Percent:92, Online:false, Age:ReadingAge.Historical } &&
              WidgetState.From([awake, InputChecks.Usb("PRO X RAPID", InputFunctions.Keyboard)!], [])
                .Rows is [{ Percent:92 }, { Connection:Connection.Wired }],
            "雷蛇有效电量与有线键盘共存，休眠时保留型号和历史，不误报未适配");
    }

    static void Logitech(Action<bool,string> check)
    {
        var bolt = Target("046D:C548",Port(0xff00,2,20));
        Task<byte[]?> Send(byte[]? req, Func<byte[],bool> accept, int timeout)
        {
            if (req == null || req[0] != 17 || req.Length != 20) throw new Exception();
            byte slot = req[1];
            if (slot > 3) return Task.FromResult<byte[]?>(null);
            int fn = req[3] >> 4;
            var b = Packet(20,17,slot,req[2],req[3]);
            switch (req[2],fn)
            {
                case (0,0):
                    b[4] = (req[4]*256+req[5]) switch
                    {
                        5 => 9, 0x1004 when slot != 2 => 12, 0x1000 => 7, _ => 0
                    };
                    break;
                case (9,2): b[4] = slot == 1 ? (byte)3 : (byte)0; break;
                case (9,0): b[4] = 4; break;
                case (9,1): Encoding.UTF8.GetBytes("Dev"+slot).CopyTo(b,4); break;
                case (12,0): b[5] = slot == 1 ? (byte)2 : (byte)0; break;
                case (12,1): b[4] = 60; break;
                case (7,0): b[4] = 35; break;
                default: throw new Exception();
            }
            b[1]++;
            if (accept(b)) throw new Exception("Cross-slot packet");
            b[1]--;
            return Task.FromResult(accept(b) ? b : null);
        }
        var found = HidPlus.Read(bolt,Send).GetAwaiter().GetResult();
        check(found.Length == 3 && found[0] is {Name:"Dev1",Kind:DeviceKind.Mouse,Percent:60} &&
            found[1] is {Name:"Dev2",Kind:DeviceKind.Keyboard,Percent:35} &&
            found[2].Percent == null && found[0].Id != found[1].Id,
            "罗技同接收器多槽独立查询、两种电量功能、无百分比时留空");
    }
}
