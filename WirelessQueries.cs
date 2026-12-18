namespace DenoBattery;

static partial class UsbQueries
{
    internal static int Interpolate(int mv, int[] x, int[] y)
    {
        if (mv <= x[0]) return y[0];
        for (int i = 1; i < x.Length; i++)
        {
            if (mv > x[i]) continue;
            int width = x[i] - x[i - 1];
            return y[i - 1] + ((mv - x[i - 1]) * (y[i] - y[i - 1]) + width / 2) / width;
        }
        return y[y.Length - 1];
    }

    internal static bool Approximate(UsbTarget target) => target.Profile.Protocol switch
    {
        BatteryProtocol.NovaPro or BatteryProtocol.Stinger or BatteryProtocol.AresonSteps => true,
        BatteryProtocol.Avnera => target.Code == "1532:051C",
        BatteryProtocol.Centurion => target.Code == "046D:0B21",
        BatteryProtocol.Nova => target.Code is "1038:220E" or "1038:2212" or "1038:2216" or "1038:2236"
            or "1038:2202" or "1038:2206" or "1038:220A" or "1038:223A" or "1038:227A" or "1038:22A4",
        BatteryProtocol.Aerox => target.Code != "1038:1890",
        _ => false
    };

    static int sequence;
    static byte NextId() => (byte)(0x40 | (Interlocked.Increment(ref sequence) & 63));

    static async Task<int?> WirelessLevel(UsbTarget d, Exchange send)
    {
        int size = d.Feature ? d.Port.Feature : d.Port.Output;
        byte[] Request(params byte[] prefix) => Frame(size, prefix);
        Task<byte[]?> Ask(byte[] q, Func<byte[], bool> filter) => send(q, filter, 650);
        byte[]? r;
        switch (d.Profile.Protocol)
        {
            case BatteryProtocol.WlMouse:
                r = await Ask(Request(0,0,0,2,2,0,0x83), b => b.Length == 65 && b[0] == 0 &&
                    b[1] is 0xa1 or 0xa2 && b[3] == 2 && b[4] == 2 && b[6] == 0x83 && b[8] <= 100);
                return r?[8];

            case BatteryProtocol.Avnera:
                r = await Ask(Request(255,10,0,253,4,18,241,2,5), b => b.Length == 64 &&
                    Starts(b,255,15,5,254,18,4,31,8,5) && b[11] != 9 && (b[12] | b[13]) != 0 && b[14] <= 100);
                return r?[14];

            case BatteryProtocol.BlackSharkX:
                byte tag = NextId();
                var q = Request(7,0,tag,0,0,0,2,7,128);
                q[62] = 0x85;
                r = await Ask(q, b => b.Length == 64 && Starts(b,7,2,tag,0,0,0,2,7,128) && b[10] <= 100 &&
                    b.Skip(3).Take(58).Aggregate((byte)0,(x,y) => (byte)(x ^ y)) == b[62]);
                return r?[10];

            case BatteryProtocol.Centurion:
                return await Centurion(d.Code, send);
            case BatteryProtocol.CorsairVoid:
                r = await Ask(Request(0xc9,0x64), b => b.Length >= 5 && b[4] is 1 or 2 or 4 or 5 && (b[2] & 127) <= 100);
                return r == null ? null : r[2] & 127;

            case BatteryProtocol.Aerox:
                // GG shares the channel. Drop unrelated replies and never reuse an offline level.
                for (int n = 0; n < 3; n++)
                {
                    r = await send(Request(0,0xd2), b => b.Length >= 4 &&
                        (b[0] == 0xd2 || Starts(b,0,0xd2) || Starts(b,0,0x40,255) || Starts(b,0x40,255)), 240);
                    if (r == null) continue;
                    int o = r[0] == 0 ? 1 : 0;
                    if (r[o] != 0xd2) return null;
                    if (d.Code == "1038:1890")
                        return r[o+1] <= 2 && r[o+2] <= 100 && (r[o+1] | r[o+2]) != 0 ? r[o+2] : null;
                    int step = r[o+1] & 127;
                    return step is >= 1 and <= 21 ? (step - 1) * 5 : null;
                }
                return null;
            case BatteryProtocol.Rival:
                r = await Ask(Request(0,0xaa,1), b => b.Length >= 4 && b[0] == 0 && b[1] is > 0 and <= 100 && b[3] <= 1);
                return r?[1];
            case BatteryProtocol.NovaPro:
                r = await Ask(Request(6,0xb0), b => b.Length >= 16 && b[0] == 6 && b[15] is 0 or 2 or 3 && b[6] <= 8 &&
                    b.Skip(2).Any(x => x != 0));
                return r == null ? null : (r[6] * 100 + 4) / 8;
            case BatteryProtocol.Arctis:
                bool old = d.Code is "1038:1260" or "1038:12AD" or "1038:1252";
                r = await Ask(Request(6,old ? (byte)0x18 : (byte)0x12), b => b.Length >= 4 && b[0] == 6 &&
                    (old ? b[2] is > 0 and <= 100 : b[2] != 1 && b[3] is > 0 and <= 100));
                return r?[old ? 2 : 3];
            case BatteryProtocol.Nova:
                r = await Ask(Request(0,0xb0), b => b.Length >= 8 && Starts(b,0,0xb0) && b.Skip(2).Any(x => x != 0));
                if (r == null) return null;
                if (d.Code is "1038:220E" or "1038:2212" or "1038:2216" or "1038:2236")
                    return r[2] != 1 && r[3] <= 4 ? r[3] * 25 : null;
                if (d.Code is "1038:2269" or "1038:226D" or "1038:2232" or "1038:2253")
                    return r[2] != 2 && r[4] <= 100 ? r[4] : null;
                if (r[4] == 0) return null;
                return Approximate(d) ? (r[3] <= 4 ? r[3]*25 : null) : r[3] <= 100 ? r[3] : null;

            case BatteryProtocol.Cloud3:
                r = await Ask(Request(0x66,0x82), b => b.Length >= 5 && Starts(b,0x66,0x82));
                if (r == null || r[2] != 1) return null;
                r = await Ask(Request(0x66,0x89), b => b.Length >= 5 && Starts(b,0x66,0x89) &&
                    (b[2] | b[3]) != 0 && b[4] <= 100);
                return r?[4];
            case BatteryProtocol.Cloud3S:
                r = await Ask(Request(12,2,3,1,0,2), b => b.Length == 64 && b[0] == 12 && b[5] == 2);
                if (r == null || r[6] != 2) return null;
                r = await Ask(Request(12,2,3,1,0,6), b => b.Length == 64 && b[0] == 12 && b[5] == 6 && b[6] is > 0 and <= 100);
                return r?[6];
            case BatteryProtocol.Cloud2:
                r = await Ask(Request(6,255,187,2), b => b.Length >= 8 && Starts(b,6,255,187,2) && b[7] is > 0 and <= 100);
                return r?[7];
            case BatteryProtocol.CloudAlpha:
                r = await Ask(Request(33,187,3), b => b.Length >= 4 && b[0] == 33 && b[2] == 3);
                if (r == null || r[3] != 0) return null;
                r = await Ask(Request(33,187,11), b => b.Length >= 4 && b[0] == 33 && b[2] == 11 && b[3] is > 0 and <= 100);
                return r?[3];
            case BatteryProtocol.Stinger:
                r = await Ask(Request(255,7,0,253,4,0,0,2,130,3,5,41,15,0,0,3,104,16),
                    b => b.Length >= 13 && b[0] == 255 && !Starts(b,255,1,0) && !Starts(b,255,18,5) && b[11] == 1);
                if (r == null) return null;
                r = await Ask(Request(255,7,0,253,4,12,241,2,1,4,240,12),
                    b => b.Length >= 13 && Starts(b,255,18,5) && b[9] is 3 or 5 or 6);
                if (r == null) return null;
                int mv = r[11] | (r[12] << 8);
                if (mv is < 3000 or > 4350) return null;
                return r[9] == 6 ? 100 : Interpolate(mv, r[9] == 5 ?
                    [3400,3831,3871,3916,3930,3946,3967,4000,4050,4090,4130] :
                    [3517,3651,3700,3738,3763,3785,3838,3905,3954,4042,4121],
                    [0,10,20,30,40,50,60,70,80,90,100]);
            default: return await OtherWireless(d, send);
        }
    }

    // Centurion exposes a bridge in the receiver and a separate feature directory in the headset.
    // Resolve both indexes every time; an ACK from the receiver is not a battery reply.
    static async Task<int?> Centurion(string code, Exchange send)
    {
        if (code == "046D:0AD8")
        {
            Task<byte[]?> Wrapped(byte index) => send(Frame(271,242,1,5,30,250,130,64,206,0,0,0,32,0,0,0,0,
                index,11,index == 0 ? (byte)1 : (byte)0,index == 0 ? (byte)4 : (byte)0),
                b => b.Length == 271 && Starts(b,242,0) && b[16] == index && b[17] == 11, 600);
            var feature = await Wrapped(0);
            if (feature == null || feature[18] is 0 or 255) return null;
            var value = await Wrapped(feature[18]);
            return value != null && value[18] <= 100 && value[20] <= 3 ? value[18] : null;
        }
        byte[] prefix = code == "046D:0AF7" ? [0x51] : [0x50,0x23];
        int start = prefix.Length + 2;
        async Task<byte[]?> Query(byte[] body, int minimum, Func<byte[],bool> accept)
        {
            byte[] packet = Frame(64,prefix);
            packet[start-2] = (byte)(body.Length + 1);
            body.CopyTo(packet,start);
            var r = await send(packet,b => b.Length == 64 && Starts(b,prefix) &&
                b[start-2] >= minimum + 1 && start + b[start-2] - 1 <= 64 && accept(b), 540);
            return r;
        }
        byte[]? first = await Query([0,1,0,3],3,b => b[start] == 0 && b[start+1] == 1 && b[start+2] is > 0 and < 255);
        if (first == null) return null;
        byte bridge = first[start+2];
        bool Reply(byte[] b, byte feature) => b[start] == bridge && b[start+1] == 16 &&
            b[start+4] == 0 && b[start+5] == feature && (b[start+6] & 240) == 0;
        var second = await Query([bridge,17,0,5,0,0,1,1,4],8,b => Reply(b,0));
        if (code == "046D:0AF7" && second != null && second[start+7] == 0)
        {
            var legacy = await send(Frame(64,81,8,0,3,26,0,3,0,4,10), b => b.Length == 64 &&
                Starts(b,81,11) && b[8] == 4 && b[10] <= 100, 540);
            return legacy?[10];
        }
        if (second == null || second[start+7] is 0 or 255) return null;
        byte index = second[start+7];
        var result = await Query([bridge,17,0,3,0,index,1],10,
            b => Reply(b,index) && b[start+7] <= 100 && b[start+9] <= 3);
        return result?[start+7];
    }
}
