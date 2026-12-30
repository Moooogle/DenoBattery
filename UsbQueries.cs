namespace DenoBattery;

// Exchange uses Windows report buffers, including byte zero for an unnumbered
// report. The same transaction sequence is run against replay data in tests.
delegate Task<byte[]?> Exchange(byte[]? request, Func<byte[], bool> accept, int milliseconds);

static partial class UsbQueries
{
    // Report 07 carries the paired product ID in little-endian order.
    internal static bool Vt3Status(byte[] b) => b.Length == 19 && b[0] == 7 && (b[1] & 15) <= 2 &&
        b[7] is 1 or 2 or 3 && b[8] is >= 1 and <= 100 && b[13] == 0x62 && b[14] == 0x46;

    static byte[] Frame(int length, params byte[] bytes)
    {
        var frame = new byte[length];
        bytes.CopyTo(frame, 0);
        return frame;
    }

    static int Sum(byte[] frame, int count) => frame.Take(count).Sum(b => (int)b) & 255;
    static bool Sum55(byte[] b) => b.Length == 17 && Sum(b, 17) == 0x55;
    static bool Starts(byte[] b, params byte[] prefix) => b.AsSpan().StartsWith(prefix);
    static Task<byte[]?> SonixStatus(Exchange send,bool acceptEmpty=false)
    {
        var ask = Frame(33,0,0x20,1);
        ask[32] = 0x21;
        // A placeholder can precede the actual level in the same read window.
        // Only AJAZZ uses the presence of an empty reply to select another page.
        return send(ask,b => b.Length == 33 && Starts(b,0,0x20,1,0) &&
            (acceptEmpty || b[4] != 0) && b[4] <= 100 &&
            Sum(b,32) == b[32] && !b.SequenceEqual(ask),600);
    }
    // Windows prepends report ID 0. The checksum excludes status and transaction ID.
    static byte RazerChecksum(byte[] frame)
    {
        byte value = 0;
        for (int i = 3; i < 89; i++) value ^= frame[i];
        return value;
    }
    static bool Eweadn(byte[] b, int sequence) => b.Length == 64 && Starts(b, 3, 0x50, 0) &&
        b[3] is > 0 and <= 58 && b[4] == sequence;
    static bool Inverted(byte[] b) => b.Length >= 13 && Starts(b, 0x11, 0xf9) &&
        ((b[2] ^ 255) | ((b[3] ^ 255) << 8)) is 0x3837 or 0x41e4 &&
        (b[4] | b[5]) != 0 && (b[4] & b[5]) != 255 && (b[11] ^ 255) <= 100;

    static bool MHub(byte[] b)
    {
        if (b.Length != 64 || !Starts(b, 0x4d, 1) || b[2] > 1 || b[3] is < 14 or > 56 ||
            b[4] != 0 || b[5] != 9 || b[6] != 0 || b[7] != 0 ||
            b[8] != 0x37 || b[9] != 0x38 || b[18] == 0 || b[20] > 100) return false;
        if (b[2] == 0) return true;
        if (b[3] > 55) return false;
        int xor = 0;
        for (int i = 2; i <= 8 + b[3]; i++) xor ^= b[i];
        return xor == 0;
    }

    // Haste 2 can report a temporary 40% while booting. Require a second
    // observation after the wake interval before accepting that first value.
    static readonly Dictionary<string,long> FirstLink = new(StringComparer.OrdinalIgnoreCase);
    internal static int? HasteLevel(string path, int? level, long now)
    {
        lock (FirstLink)
        {
            if (!level.HasValue) { FirstLink.Remove(path); return null; }
            if (!FirstLink.TryGetValue(path, out var since)) FirstLink[path] = since = now;
            return level == 40 && now - since < 6000 ? null : level;
        }
    }

    public static async Task<int?> Poll(UsbTarget d, Exchange exchange)
    {
        var profile = d.Profile;
        var p = profile.Protocol;
        int size = d.Port.Output;
        Task<byte[]?> Ask(byte[]? query, Func<byte[], bool> accept, int ms = 600) =>
            exchange(query, accept, ms);
        byte[]? r;
        switch (p)
        {
            case BatteryProtocol.BetopKp70C:
                if (d.InputId == null || d.Code != "20BC:5174" || !d.Port.Is(0xff,3) ||
                    !d.Port.Interface(1) || !d.Port.Duplex(64)) return null;
                r = await Ask(Frame(64,2,0x15), b => b.Length == 64 && Starts(b,2,0x15) &&
                    b[2] is > 0 and <= 100 && b[3] == 0 && (b[4] & 0xf0) == 0x50,750);
                return r?[2];
            case BatteryProtocol.EposH3:
                return (await EposBattery(d, exchange)).Percent;
            case BatteryProtocol.XcMouse:
                return await XcBattery(exchange);
            case BatteryProtocol.Fa65:
                r = await Ask(null, Fa65Reading, 1800);
                if (r != null && r[1] is 0x73 or 0x74 && r[4] == 100)
                {
                    // A lone full reading can be emitted on reconnect.
                    byte model = r[1];
                    r = await Ask(null, b => Fa65Reading(b) && b[1] == model, 1800);
                }
                return r?[4];
            case BatteryProtocol.Yjx:
                return await YjxBattery(d.Port, exchange);
            case BatteryProtocol.MchoseG87:
                // Wired report 06. Firmware may change the header flags and length on reply.
                r = await Ask(Frame(520, 6, 0x82, 1, 0, 1, 0, 6, 0), b =>
                    b.Length == 520 && Starts(b, 6, 0x82) && b[5] == 0 &&
                    b.AsSpan(8,6).SequenceEqual(new byte[] { 3,0,0,0,2,0x1c }));
                if (r == null) return null;
                r = await Ask(Frame(520, 6, 0x87, 0, 0, 1, 0, 2, 0), b =>
                    b.Length == 520 && Starts(b, 6, 0x87) && b[5] == 0 && b[8] is > 0 and <= 100);
                return r?[8];

            case BatteryProtocol.Razer:
                var battery = Frame(91, 0, 0, 0x1f, 0, 0, 0, 2, 7, 0x80);
                battery[89] = RazerChecksum(battery);
                r = await Ask(battery, b => b.Length == 91 &&
                    Starts(b, 0, 2, 0x1f, 0, 0, 0, 2, 7, 0x80, 0) && b[10] != 0 &&
                    b[89] == RazerChecksum(b) && b[90] == 0);
                // A sleeping receiver can return zero. Never refresh history with it.
                return r == null ? null : Math.Max(1, (r[10] * 100 + 127) / 255);

            case BatteryProtocol.BitMouse:
                r = await Ask(Frame(64, 8, 0x7d, 0x72, 2, 0, d.Code == "373B:1154" ? (byte)0 : (byte)1, 7, 1),
                    b => InputIdentity.AtkPercent(b).HasValue && (profile.Cable || b[7] > 0), 1200);
                return r?[7];

            case BatteryProtocol.Compx:
            case BatteryProtocol.Areson:
            case BatteryProtocol.AresonSteps:
                bool split = p != BatteryProtocol.Compx;
                if (!split && !profile.Cable && d.Code is "3554:F527" or "3554:FB35")
                {
                    var online = Frame(17, 8, 3);
                    online[16] = 0x4a;
                    r = await Ask(online, b => Sum55(b) && Starts(b, 8, 3, 0) && b[5] == 1, 250);
                    if (r != null && r[6] == 0) return null;
                }
                var power = Frame(17, 8, 4);
                power[16] = 0x49;
                r = await Ask(power, b => Sum55(b) && b[0] == (split ? 9 : 8) && b[1] == 4 &&
                    b[2] == 0 && b[5] == 2 && b[6] <= 100 && (split || b[6] > 0));
                if (r == null) return null;
                if (p == BatteryProtocol.AresonSteps) return r[6] <= 10 ? r[6] * 10 : null;
                return r[6];

            case BatteryProtocol.Rapoo when d.Code == "24AE:1462":
                r = await Ask(null,Vt3Status,5500);
                return r?[8];

            case BatteryProtocol.Rapoo:
                r = await Ask(null, b => b.Length == d.Port.Input && b[0] == 7 &&
                    (b[1] & 15) <= 2 && b[7] is 1 or 2 && b[8] <= 100, 5500);
                return r?[8];

            case BatteryProtocol.Solakaka:
                r = await Ask(null, b => b.Length == 32 && b[0] == 4 && b[1] == 1 &&
                    b[4] <= 100 && b[5] <= 1, 5600);
                return r?[4];

            case BatteryProtocol.DragonflyStatus:
                return await DragonflyBattery(d,exchange);
            case BatteryProtocol.GlwKeyboard:
                return await GlwBattery(d,exchange);
            case BatteryProtocol.MchoseA7Pro:
                if (d.Code!="5253:1021" || d.Profile.Model!="MCHOSE A7 Pro" || !UsbProfiles.A7Control(d.Port)) return null;
                var a7Request=Frame(65,0x11,0xf9);
                for (int i=2;i<21;i++) a7Request[i]=0xff;
                var a7=await exchange(a7Request,b=>A7Level(b)!=null,500);
                return a7==null ? null : A7Level(a7);
            case BatteryProtocol.HfdKeyboard:
                return await KeyboardStatus(d,exchange);
            case BatteryProtocol.SonixRadio:
                if (d.Code != "0C45:FEFE" || !d.Port.SonixRadio) return null;
                var level = await SonixStatus(exchange);
                if (level == null) return null;
                // Check the paired keyboard, not just the receiver, on every
                // sample. No other request follows an unknown identity.
                var identify = Frame(33,0,2);
                identify[32] = 2;
                var identity = await exchange(identify,b => b.Length == 33 && Starts(b,0,2,0,0) &&
                    b[8] == 0x45 && b[9] == 0x0c && b[10] == 6 && b[11] == 0x80 &&
                    Sum(b,32) == b[32],600);
                return identity == null ? null : level[4];
            case BatteryProtocol.Sonix:
                r = await SonixStatus(exchange);
                return r != null && r[4] > 0 ? r[4] : null;

            case BatteryProtocol.F99:
                r = await Ask(Frame(33, 0, 0xaa, 0x10, 0x18), b => b.Length == 33 &&
                    Starts(b, 0, 0x55, 0x10, 0x18, 0) && b[13] == 0x45 && b[14] == 12 &&
                    b[15] == 10 && b[16] == 0x80 && b[26] is > 0 and <= 100);
                if (r == null) return null;
                await Ask(Frame(33, 0, 0xaa, 0x10, 0x18, 0x18, 0, 0, 1),
                    b => Starts(b, 0, 0x55, 0x10, 0x18, 0x18), 180);
                return r[26];

            case BatteryProtocol.ByKeyboard:
            case BatteryProtocol.Vgn:
                if (d.Code == "3554:FA09") return await ByReceiver(exchange);
                var by = Frame(20, 0x13, 0x4a, 1);
                by[19] = 0x5e;
                r = await Ask(by, b => b.Length == 20 && (Starts(b, 0x13, 0x4a, 1, 0) ||
                    p == BatteryProtocol.ByKeyboard && Starts(b, 0x13, 0xca, 1, 0)) &&
                    b[5] is > 0 and <= 100 && (b[6] & 0xee) == 0 && (Sum(b, 19) == b[19] ||
                    p == BatteryProtocol.ByKeyboard && b[19] == 0));
                if (d.Code == "41E4:2004" && r != null && (r[6] & 0x10) != 0 && r[5] == 50) return null;
                return r?[5];

            case BatteryProtocol.MonsGeek:
                r = await Ask(Frame(65, 0, 0xf7, 0, 0, 0, 0, 0, 0, 8),
                    b => b.Length >= 7 && b[0] == 0 && b[5] == 1 && b[6] == 1 &&
                        (b[1] != 0 && b[2] is > 0 and <= 100 && b[3] == 0 ||
                         b[1] is > 1 and <= 100 && b[2] == 0 && b[3] == 1 && b[4] == 1));
                // The published 4011 capture and annotated layout differ by one
                // byte. Match the reserved/status fields, never a sleeping zero.
                return r == null ? null : r[3] == 0 ? r[2] : r[1];

            case BatteryProtocol.Haste:
                r = await Ask(Frame(65, 0, 0x51), b => b.Length == 65 && Starts(b, 0, 0x51) &&
                    (d.Code != "0951:16E1" || Starts(b,0,0x51,0,0,3)) && b[5] is > 0 and <= 100 && b[6] <= 2, 800);
                return r?[5];

            case BatteryProtocol.Haste2:
                if (!profile.Cable)
                {
                    r = await Ask(Frame(64, 0x52, 1), b => b.Length >= 3 && Starts(b, 0x53, 1), 300);
                    if (r != null && r[2] != 1) return HasteLevel(d.Port.Path, null, 0);
                }
                r = await Ask(Frame(64, 0x50, 2), b => b.Length >= 8 && Starts(b, 0x51, 2) &&
                    b[2] <= 100 && b[3] <= 2, 850);
                return profile.Cable ? r?[2] : HasteLevel(d.Port.Path, r?[2], System.Diagnostics.Stopwatch.GetTimestamp() /
                    Math.Max(1L, System.Diagnostics.Stopwatch.Frequency / 1000));

            case BatteryProtocol.V9:
                r = await Ask(Frame(size, 0x55, 0x65, 1), b => b.Length == 64 && Starts(b, 0x55, 0x65) &&
                    b[2] is > 0 and <= 100 && (b[3] == 2 || b[3] == 4 && b[2] == 100 &&
                    d.Code == "291D:385D" && d.Port.Product.Equals("MCHOSE V9 PRO", StringComparison.OrdinalIgnoreCase)), 1000);
                return r?[2];
            case BatteryProtocol.A7:
                r = await Ask(Frame(size, 0x55, 0x65, 1), b => b.Length >= 4 &&
                    Starts(b, 0x55, 0x65) && b[2] <= 100 && b[3] is 0 or 2);
                return r?[2];

            case BatteryProtocol.NearLink:
                r = await Ask(Frame(64, 0xa0, 2), b => b.Length == 64 && Starts(b, 0xa1, 2) && b[22] <= 100);
                return r?[22];

            case BatteryProtocol.L7Mix:
                r = await Ask(Frame(21, 0x51, 6), b => b.Length == 21 && Starts(b, 0x51, 6) &&
                    b[4] == 0x8a && b[5] == 0x24 && b[6] == 0x4e && b[7] == 0xff &&
                    (b[10] & 15) == (profile.Cable ? 0 : 9) && b[11] <= 100 && b[12] <= 1, 200);
                return r?[11];

            case BatteryProtocol.Eweadn:
                bool rk = d.Code is "372E:1019" or "372E:101F";
                if (!profile.Cable && !rk)
                {
                    r = await Ask(Frame(64, 3, 0x97, 0x50, 0, 0, 0x47), b => Eweadn(b, 0));
                    if (r == null || r[6] != 1) return null;
                }
                r = await Ask(Frame(64, 3, 0x22, 0x50, 0, 2, 0x4f, 0x81), b =>
                    Eweadn(b, 2) && b[5] == 1 && (b[6] & 127) <= 100);
                if (r == null && !rk)
                    r = await Ask(Frame(64, 3, 0x20, 0x50, 0, 0, 0x4f, 0x81), b =>
                        Eweadn(b, 0) && b[3] >= 2 && (b[6] & 127) <= 100);
                return r == null ? null : r[6] & 127;

            case BatteryProtocol.G3:
                if (!profile.Cable)
                {
                    r = await Ask(Frame(65, 0, 0x55, 0xed), b => b.Length == 65 && Starts(b, 0, 0xaa, 0xed));
                    if (r == null || r[9] is not (0 or 2)) return null;
                }
                r = await Ask(Frame(65, 0, 0x55, 0x30, 0xa5, 11, 0x2e, 1, 1, 1), b =>
                    b.Length == 65 && Starts(b, 0, 0xaa, 0x30) && b[9] is > 0 and <= 100 && b[10] <= 1);
                return r?[9];

            case BatteryProtocol.MHub:
                r = await Ask(Frame(64, 0x4d, 1, 1, 0, 0, 9, 0, 0, 8), MHub, 1500);
                return r?[20];

            case BatteryProtocol.K7:
                var status = Frame(21, 0x11, 0xf9);
                r = await Ask(status, Inverted);
                if (r == null) return null;
                var repeat = await Ask(status, Inverted);
                return repeat != null && r.Take(13).SequenceEqual(repeat.Take(13)) ? r[11] ^ 255 : null;

            default: return await WirelessLevel(d, exchange);
        }
    }
}
