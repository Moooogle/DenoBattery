namespace DenoBattery;

static partial class UsbQueries
{
    // Same VID/PID, different status pages. Select by the full name on MI_03.
    static async Task<int?> KeyboardStatus(UsbTarget d, Exchange send)
    {
        bool x87 = d.Profile.Model.Length == 0;
        if (d.Profile.Model is "GS3101T-PRO" or "Langtu T87")
        {
            bool t87 = d.Profile.Model == "Langtu T87";
            if (d.Code != "0C45:FEFE" || !d.Port.Interface(3) || !d.Port.Is(0xff60,0x61) ||
                !d.Port.Duplex(33) || d.Port.Feature != 0 ||
                !d.Port.Product.Equals(t87 ? "Langtu T87-2.4G" : "GS3101T-PRO 2.4G",StringComparison.OrdinalIgnoreCase)) return null;
            return await DeviceInfoBattery(send,33,t87 ? (byte)6 : (byte)9,secondPage:true);
        }
        if (d.Profile.Model is "AJAZZ AK980 PRO" or "AJAZZ AK820MAX")
            return await AjazzKeyboardStatus(d,send);
        var ask = Frame(33,0,0xaa,0x10,0x18);
        if (x87) ask[7] = 1;
        bool received = false, allowFallback = true;
        bool Status(byte[] b)
        {
            if (b.Length != 0) received = true;
            if (b.Length != 33 || !Starts(b,0,0x55,0x10,0x18,0)) return false;
            // Keep listening through empty pages and stale identities, without
            // retrying another command on an unexpected receiver.
            if (x87)
            {
                if (b[5] == 0 && b.Skip(21).Take(5).All(x => x == 0)) return false;
                allowFallback = false;
                if (b[5] != 0 || !b.AsSpan(21,5).SequenceEqual(new byte[]{2,0,5,0,2})) return false;
            }
            return b[26] is > 0 and <= 100;
        }
        var page = await send(ask,Status,600);
        // On wake an F87ProV2 may accept the write and miss the first page.
        // Retry silence once, never a rejected page or a different FEFE model.
        if (page == null && !received && d.Code == "0C45:FEFE" && d.Profile.Model == "AULA F87ProV2" &&
            d.Port.Product.Equals("AULA F87ProV2D Dongle",StringComparison.OrdinalIgnoreCase))
            page = await send(ask,Status,600);
        if (x87 && page == null && allowFallback)
        {
            var fallback = await SonixStatus(send);
            return fallback != null && fallback[4] != 0 ? fallback[4] : null;
        }
        return page?[26];
    }

    static async Task<int?> AjazzKeyboardStatus(UsbTarget d, Exchange send)
    {
        bool max = d.Profile.Model == "AJAZZ AK820MAX";
        int size = d.Port.Output;
        if (size == 33)
        {
            var legacy = await SonixStatus(send,acceptEmpty:true);
            if (legacy != null && legacy[4] > 0) return legacy[4];
            if (!max && legacy != null) return null;
        }
        else if (max || size != 65) return null;

        return await DeviceInfoBattery(send,size,max ? (byte)0x44 : (byte)0x39,secondPage:max);
    }

    // Only the exact model determines the expected product in device info.
    // The shared receiver PID alone cannot identify a keyboard.
    static async Task<int?> DeviceInfoBattery(Exchange send, int size, byte pid, bool secondPage)
    {
        byte length = size == 65 ? (byte)48 : (byte)24;
        var request = Frame(size,0,0xaa,0x10,length);
        if (size == 65) request[7] = 1;
        var info = await send(request, b => b.Length == size && Starts(b,0,0x55,0x10,length,0,0) &&
            b[13] == 0x45 && b[14] == 0x0c && b[15] == pid && b[16] == 0x80 &&
            b[25] == 2 && b[26] is > 0 and <= 100,500);
        if (info == null) return null;
        if (secondPage)
        {
            var tail = await send(Frame(33,0,0xaa,0x10,24,24,0,0,1),
                b => b.Length == 33 && Starts(b,0,0x55,0x10,24,24,0,0,1),500);
            if (tail == null) return null;
        }
        return info[26];
    }

    // G-HUB 1.1.0.31 requests six keyboard status bytes at offset zero.
    // The request carries the little-endian sum of bytes 3..63 at 1..2.
    static async Task<BatteryDevice[]> Mk71(UsbTarget d, Exchange send)
    {
        var request = Frame(64,4,0x20,0,0x1a,6);
        var reply = await send(request, b => b.Length == 64 && b[0] == 4 && b[3] == 0x1a &&
            b[4] == 6 && b[5] == 0 && b[6] == 0 && b[7] < 0xfe && b[8] <= 100 &&
            b[9] <= 2 && !b.SequenceEqual(request), 900);
        return reply == null ? [] : [new(d.Port.Path,d.Profile.Model,DeviceKind.Keyboard,reply[8])];
    }

    static async Task<BatteryDevice[]> AulaWired(UsbTarget d, Exchange send)
    {
        // 258A:010C is shared. Feature 06 identity must contain a known
        // six-byte model code before requesting power. Never write settings.
        var info = await send(Frame(520,6,0x82,1,0,1,0,6), b => b.Length == 520 &&
            Starts(b,6,0x82) && b[5] == 0 && b[6] == 6 && b[7] == 0 &&
            b[8] == 3 && b[9] == 0 && b[10] == 0 && b[11] == 0 &&
            (b[12] == 0 && b[13] == 0xa4 || b[12] == 1 && b[13] == 0x58),500);
        if (info == null) return [];
        string name = info[13] == 0xa4 ? "AULA F99" : "AULA F99 Pro";
        var power = await send(Frame(520,6,0x87,2,0,1,0,2),b => b.Length == 520 &&
            Starts(b,6,0x87) && b[5] == 0 && b[6] == 2 && b[7] == 0 && b[8] <= 100 &&
            b[9] is 1 or 0x10 or 0x11,500);
        return [new(d.Port.Path,name,DeviceKind.Keyboard,power?[8],power == null ? Connection.Usb : Connection.Device)];
    }

    static async Task<BatteryDevice> XcFeature(UsbTarget target, Exchange send)
    {
        byte seq = NextId();
        var reply = await send(Frame(33,12,1,32,0,seq), b => b.Length == 33 &&
            Starts(b,12,1,32,0,seq,1,16,0) && b[21] == 1 && b[18] <= 100 && b[19] <= 2 &&
            (b.AsSpan(8,4).SequenceEqual("M057"u8) || b.AsSpan(8,4).SequenceEqual("M137"u8)) &&
            !(b[19] == 1 && b[18] == 100) && (b[19] != 2 || b[18] == 100), 600);
        if (reply == null) return target.Reading(null);
        return target.Reading(reply[18]) with { Name = reply[9] == '0' ? "AULA SC580SE" : "AULA SC580" };
    }

    static byte EposCrc(byte[] data, int end)
    {
        int crc = 255;
        for (int i = 13; i < end; i++)
        {
            crc ^= data[i];
            for (int bit = 0; bit < 8; bit++)
                crc = ((crc << 1) ^ ((crc & 128) != 0 ? 7 : 0)) & 255;
        }
        return (byte)crc;
    }

    static async Task<BatteryDevice> EposBattery(UsbTarget device, Exchange send)
    {
        Task<byte[]?> Read(byte target, byte group, byte command, int maximum)
        {
            var request = Frame(107,1,0xeb,0xfe,1,0,4,0,target,0,4,0,0,0,group,0,command,0);
            request[11] = EposCrc(request,17);
            return send(request, b => b.Length == 107 &&
                Starts(b,1,0xeb,0xfe,1,0,4,0,(byte)(target-1),0,6,0) && b[12] == 0 &&
                b[13] == group && b[14] == 0 && b[15] == command && b[16] == 0 &&
                b[17] <= maximum && b[18] == 0 && b[11] == EposCrc(b,19), 650);
        }
        bool cable = device.Profile.Cable;
        if (!cable && (await Read(1,1,9,1))?[17] != 1) return device.Reading(null);
        var reply = await Read(cable ? (byte)1 : (byte)5,18,3,100);
        // A positive radio link is independent of whether the battery query timed out.
        if (!cable && reply == null)
            return new(device.Port.Path, device.Profile.Model, DeviceKind.Earbuds, null, Connection.Device);
        return device.Reading(reply?[17]);
    }

    // Both report layouts include the Windows zero report ID. A missing
    // notification is common, so fall back to the receiver's read-only status.
    static async Task<int?> XcBattery(Exchange send)
    {
        bool Notification(byte[] b) => b.Length == 33 && Starts(b,0,0xc0,1) &&
            b[3] is > 0 and <= 100 && b[4] <= 1;
        var pushed = await send(null, Notification, 120);
        if (pushed != null) return pushed[3];
        var reply = await send(Frame(33,0,16), b => Notification(b) ||
            b.Length == 33 && Starts(b,0,16,0) && b[4] != 0 && b[13] <= 2 &&
            b[14] is > 0 and <= 100 && b[15] == 1 &&
            (b.Skip(5).Take(27).Sum(v => (int)v) & 255) == b[32], 650);
        return reply == null ? null : reply[reply[1] == 0xc0 ? 3 : 14];
    }

    static bool Fa65Reading(byte[] b)
    {
        if (b.Length != 5 || b[0] != 3 || b[4] is 0 or > 100) return false;
        return b[1] switch
        {
            0x10 or 0x91 or 0x21 or 0x29 or 0x30 or 0x32 or 0x34 or 0x37 or 0x38 or
            0x39 or 0x3a or 0x3d or 0x3f or 0x50 or 0x56 => b[2] == 0x40 && b[3] == 1,
            0x93 => b[2] == 0x40 && b[3] <= 1,
            0x71 or 0x73 or 0x74 or 0x76 or 0x77 or 0x78 or 0x79 or 0x90 or 0x95 =>
                b[2] is 0x40 or 0x41 && b[3] <= 1,
            _ => false
        };
    }

    static async Task<int?> YjxBattery(HidPort port, Exchange send)
    {
        if (port.Duplex(65))
        {
            var legacy = await send(Frame(65,0,0x55,0x30,0xa5,11,46,1,1,1), b => b.Length == 65 &&
                Starts(b,0,0xaa,0x30,0xa5) && b[5] is 10 or 46 && b[6] == 1 && b[7] == 1 && b[8] == 1 &&
                b[9] is > 0 and <= 100 && b[10] <= 1, 700);
            return legacy?[9];
        }
        var link = await send(Frame(64,0xf0,0xed,1), b => b.Length == 64 &&
            Starts(b,0xf0,0xed,1) && b[3] is 1 or 2, 400);
        if (link == null || link[3] != 2) return null;
        var reply = await send(Frame(64,0xf0,0x30,0xa5,11,46,1,1,1), b => b.Length == 64 &&
            Starts(b,0xf0,0x30,0xa5) && b[4] == 46 && b[5] == 1 && b[6] == 1 && b[7] == 1 &&
            b[8] is > 0 and <= 100 && b[9] <= 1 && (b.Skip(4).Sum(v => (int)v) & 255) == b[3], 700);
        // Some EWEADN freq-c firmware returns a checksummed, constant 100.
        if (reply?[8] == 100 && port.Product.StartsWith("EWEADN ", StringComparison.OrdinalIgnoreCase)) return null;
        return reply?[8];
    }

    // Some FA09 keyboards respond only to the zero-selector variant. Do not
    // accept an unchecked zero-selector response or retry a successful query.
    static async Task<int?> ByReceiver(Exchange send)
    {
        bool Status(byte[] b) => b.Length == 20 && b[0] == 19 && (b[1] & 127) == 74 &&
            b[2] <= 1 && b[3] == 0 && b[5] is > 0 and <= 100 && (b[6] & 0xee) == 0 &&
            (Sum(b,19) == b[19] || b[19] == 0 && b[2] == 1);
        var query = Frame(20,19,74,1);
        query[19] = 94;
        var reply = await send(query, Status, 1300);
        if (reply != null) return reply[5];
        var alternate = Frame(20,19,74,0);
        alternate[19] = 93;
        return (await send(alternate, Status, 1300))?[5];
    }
}
