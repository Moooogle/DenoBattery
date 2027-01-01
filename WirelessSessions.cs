namespace DenoBattery;

static partial class UsbQueries
{
    static byte Xor(byte[] b, int first, int end)
    {
        byte value = 0;
        for (int i = first; i < end; i++) value ^= b[i];
        return value;
    }

    internal static async Task<BatteryDevice[]> ReadWireless(UsbTarget d, Exchange send, Func<byte[],Task<bool>> write)
    {
        switch (d.Profile.Protocol)
        {
            case BatteryProtocol.Semico:
                if (d.Code!="1A2C:8FFF" || !d.Port.Interface(0) || !d.Port.Is(0xff02,2) ||
                    !d.Port.Duplex(65) || d.Port.Feature!=0) return [];
                var frame=await send(null,ReceiverNotifications.SemicoLive,5600);
                var samples=new ReceiverNotifications(d.Profile.Protocol,d.Code);
                if (frame!=null) samples.Observe(frame,0);
                return [samples.Reading(d,0,out _)];
            case BatteryProtocol.AulaWired: return await AulaWired(d,send);
            case BatteryProtocol.Mk71: return await Mk71(d,send);
            case BatteryProtocol.EposH3: return [await EposBattery(d,send)];
            case BatteryProtocol.XcFeature: return [await XcFeature(d,send)];
            case BatteryProtocol.LeobogGm3: return await LeobogGm3(d, send);
            case BatteryProtocol.Finalmouse: return [await Finalmouse(d, send, write)];
            case BatteryProtocol.Bragi: return await Slipstream(d, send);
            case BatteryProtocol.BlackShark: return [d.Reading(await Shark(d, send, write))];
            case BatteryProtocol.SharkPa: return [d.Reading(await SharkRemote(send, write))];
            case BatteryProtocol.Hero68: return [d.Reading(await Hero(send, write))];
            case BatteryProtocol.Rawm: return [d.Reading(await Rawm(d, send, write))];
            default: return [d.Reading(await Poll(d,send)) with { Estimated = Approximate(d) }];
        }
    }

    static async Task<BatteryDevice[]> LeobogGm3(UsbTarget target, Exchange send)
    {
        // Report 09 is shared by several brands. Check the six-byte model signature first.
        Task<byte[]?> Read(byte command, byte argument, byte length)
        {
            var request = Frame(520, 9, 0, command, argument, 1, 0, length, 0);
            request[1] = (byte)(command + argument + 1 + length);
            return send(request, b => b.Length == 520 && b[0] == 9 && b[2] == command &&
                (b[3] == argument || command == 7 && b[3] == 1) &&
                b[4] == 1 && b[5] == 0 && b[6] == length && b[7] == 0, 350);
        }
        var identity = await Read(5, 1, 6);
        if (identity == null || !identity.AsSpan(8,6).SequenceEqual(new byte[] { 4,0,0,0,0,0x22 })) return [];
        var link = await Read(7, 0, 1);
        if (link?[8] != 1) return [target.Reading(null)];
        var battery = await Read(9, 1, 1);
        return [target.Reading(battery?[8] is > 0 and <= 100 ? battery[8] : null)];
    }

    static async Task<int?> Shark(UsbTarget d, Exchange send, Func<byte[],Task<bool>> write)
    {
        bool direct = d.Code is "1532:0565" or "1532:0574";
        byte id = d.Code == "1532:0565" ? (byte)(0x60 | (NextId() & 31)) : (byte)0x60;
        byte[] Query(byte route, byte command)
        {
            var q = Frame(64,2,0,id,0,0,0,4,0,0,route,command);
            q[62] = Xor(q,0,62);
            return q;
        }
        if (!direct)
        {
            if (!await write(Query(0,2)) || !await write(Query(0,42)) || !await write(Query(128,42))) return null;
            await Task.Delay(250);
        }
        var r = await send(Query(128,33), b => b.Length == 64 && b[0] == 2 && b[2] == id &&
            b[10] == 33 && b[12] >= 1 && b[13] <= 100 && (!direct || b[62] == Xor(b,1,62)) &&
            (d.Code != "1532:0574" || Starts(b,2,2,96,0,0,0,5,0,128,128,33,1,1)),650);
        return r?[13];
    }

    static async Task<int?> SharkRemote(Exchange send, Func<byte[],Task<bool>> write)
    {
        byte[] Remote(byte enabled) => Frame(64,2,128,7,0,0,80,65,14,0,2,225,enabled);
        try
        {
            for (int i = 0; i < 2; i++)
            {
                if (!await write(Remote(1))) return null;
                await Task.Delay(35);
            }
            var r = await send(Frame(64,2,128,8,0,0,80,65,8,0,3,33), b => b.Length == 64 &&
                b[0] == 2 && b[12] == 33 && b[13] == 1 && b[14] >= 1 && b[15] <= 100,450);
            return r?[15];
        }
        finally { await write(Remote(0)); }
    }

    static async Task<BatteryDevice> Finalmouse(UsbTarget d, Exchange send, Func<byte[],Task<bool>> write)
    {
        bool ulx = d.Code == "361D:0100";
        byte report = ulx ? (byte)4 : (byte)1;
        byte[] Get(int command) => Frame(d.Port.Output,report,2,(byte)(128 | command),0);
        if (!await write(Get(ulx ? 21 : 57))) return d.Reading(null);
        int? percent = null, millivolts = null;
        bool offline = false, charging = false;
        // Consume the whole burst. The link-down notification can follow an old voltage.
        await send(Get(96), b =>
        {
            if (b.Length < 5 || b[0] != report+1 || b[3] == 0 || b[1] != 2+b[3] || b.Length < 4+b[3]) return false;
            switch (b[2])
            {
                case 36: offline |= b[4] == 0; break;
                case 37: charging = b[4] != 0; break;
                case 38 when b[3] >= 3 && b[4] <= 100: percent = b[4]; break;
                case 5 when b[3] >= 2: millivolts = b[4] | b[5] << 8; break;
            }
            return offline;
        }, 850);
        if (offline) return d.Reading(null);
        if (percent.HasValue || charging || millivolts is not (>= 3000 and <= 4500)) return d.Reading(percent);
        return d.Reading(Interpolate(millivolts.Value,[3000,3620,3660,3740,3880,4170,4380],
            [0,5,10,25,50,75,100])) with { Estimated = true };
    }

    static async Task<BatteryDevice[]> Slipstream(UsbTarget d, Exchange send)
    {
        bool numbered = d.Port.Output == 64;
        bool plain = !numbered && d.Code == "1B1C:2B00";
        async Task<uint?> Property(byte slot, byte prop)
        {
            byte target = (byte)(8 + slot);
            byte[] prefix = plain ? [0,target,2,prop] : numbered ? [2,target,2,prop] : [0,2,target,2,prop];
            int offset = (d.Port.Input == 65 ? 1 : 0) + (plain ? 0 : 1);
            var r = await send(Frame(d.Port.Output,prefix), b => b.Length == d.Port.Input &&
                (b.Length != 65 || b[0] == 0) && (plain || b[offset-1] == 2) &&
                b[offset] == slot && b[offset+1] == 2 && b[offset+2] == 0, 230);
            return r == null ? null : BitConverter.ToUInt32(r,offset+3);
        }
        uint? mask = await Property(0,0x36);
        if (mask == null && !numbered)
        {
            plain = !plain;
            mask = await Property(0,0x36);
            if (mask == null) plain = !plain;
        }
        var result = new List<BatteryDevice>();
        for (byte slot = 1; slot <= 3; slot++)
        {
            if (mask != null && (mask & (1 << slot)) == 0) continue;
            uint? pid = await Property(slot,0x12);
            // A shared receiver may represent a mouse, keyboard or headset. Do not guess its kind.
            var model = pid switch
            {
                0x1b7e => "Corsair Dark Core RGB Pro SE",
                0x2b22 => "Corsair Scimitar Elite Wireless SE",
                >= 0x0a00 and <= 0x0aff => "Corsair",
                _ => null
            };
            if (model == null) continue;
            uint? level = await Property(slot,15);
            if (level is not (>= 1 and <= 1000)) continue;
            result.Add(new($"{d.Port.Path}|{slot}|{pid:X4}",model, pid < 0x0b00 ? DeviceKind.Earbuds : DeviceKind.Mouse,
                (int)(level.Value + 5) / 10, Connection.Receiver));
        }
        return result.ToArray();
    }

    static async Task<int?> Hero(Exchange send, Func<byte[],Task<bool>> write)
    {
        byte Check(byte[] b, int end) => (byte)(Sum(b,end) - b[0]);
        // Four 14-byte fragments of the 09 87 battery request followed by a checksum trailer.
        for (byte n = 1; n <= 5; n++)
        {
            byte[] q = Frame(20,9,102,(byte)(5 | (n & 4) << 5),(byte)(n | (n & 2) << 6),
                (byte)((n == 5 ? 8 : 14) | (n & 1) << 7));
            if (n == 1) { q[5] = 9; q[6] = 135; q[9] = 1; }
            if (n == 5) { q[12] = 255 - (9 + 135 + 1); q[13] = Check(q,13); }
            else q[19] = Check(q,19);
            if (await send(q,b => b.Length == 20 && Starts(b,9,102,q[2],q[3],(byte)(q[4]&128)) &&
                b[5] == Check(b,5),180) == null) return null;
        }
        int? level = null;
        for (int index = 1; index <= 5; index++)
        {
            var r = await send(null,b => b.Length == 20 && Starts(b,9,102) && (b[3]&127) == index &&
                (index == 5 ? (b[4]&127) == 7 : (b[4]&127) == 14 && b[19] == Check(b,19)),160);
            if (r == null) return null;
            var ack = Frame(20,9,102,r[2],r[3],(byte)(r[4]&128));
            ack[5] = Check(ack,5);
            if (!await write(ack)) return null;
            if (index == 1 && r[5] == 135 && r[11] is > 0 and <= 100) level = r[11];
        }
        return level;
    }
}
