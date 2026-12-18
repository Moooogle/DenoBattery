using System.Text;

namespace DenoBattery;

// HID++ 2.0 long reports. A feature number is resolved independently in
// each slot for each poll. It must never be reused across paired devices.
static class HidPlus
{
    public static async Task<BatteryDevice[]> Read(UsbTarget device, Exchange send, Exchange? shortReport = null)
    {
        int slots = device.Code is "046D:C52B" or "046D:C532" or "046D:C548" ? 6 :
            device.Code is "046D:C52F" or "046D:C534" ? 2 : 1;
        var found = new List<BatteryDevice>();
        for (byte slot = 1; slot <= slots; slot++)
        {
            byte index = device.Profile.Cable ? (byte)255 : slot;
            var d = await ReadSlot(device.Port.Path, index, send);
            if (d == null && shortReport != null && UsbProfiles.IsLegacyReceiver(device.Code))
                d = await Legacy(device.Port.Path, slot, send, shortReport);
            if (d != null) found.Add(d);
        }
        return found.ToArray();
    }

    // Only ask for legacy registers when a ping explicitly reports "invalid sub-ID".
    // A receiver can have both 1.0 and 2.0 devices in different slots.
    static async Task<BatteryDevice?> Legacy(string path, byte slot, Exchange send, Exchange shortReport)
    {
        var ping = await shortReport([0x10, slot, 0, 0x1d, 0, 0, 0x5a],
            b => b.Length == 7 && b[0] == 16 && b[1] == slot &&
                (b[2] == 0 && b[3] == 0x1d || b[2] == 0x8f && b[3] == 0 && b[4] == 0x1d), 120);
        if (ping == null || ping[2] != 0x8f || ping[5] != 1) return null;
        var query = new byte[20];
        query[0] = 17; query[1] = 255; query[2] = 0x83; query[3] = 0xb5; query[4] = (byte)(31 + slot);
        var pair = await send(query, b => b.Length == 20 && b.Take(5).SequenceEqual(query.Take(5)), 180);
        if (pair == null || (pair[7] | pair[8]) == 0) return null;
        int type = pair[11] & 15;
        if (type is not (1 or 2 or 3 or 8)) return null;
        DeviceKind kind = type is 1 or 3 ? DeviceKind.Keyboard : DeviceKind.Mouse;
        Task<byte[]?> Register(byte register) => shortReport([16, slot, 0x81, register, 0, 0, 0],
            b => b.Length == 7 && b[0] == 16 && b[1] == slot && b[2] == 0x81 && b[3] == register, 180);
        var charge = await Register(13);
        int? level = charge != null && charge[4] is > 0 and <= 100 ? charge[4] : null;
        bool estimated = level == null;
        if (estimated)
        {
            var status = await Register(7);
            level = status?[4] switch { 1 => 5, 3 => 20, 5 => 50, 7 => 100, _ => null };
        }
        return level == null ? null : new($"{path}|{slot}|{kind}|{pair[7]:X2}{pair[8]:X2}",
            "", kind, level, Connection.Receiver, Estimated: estimated);
    }

    static readonly int[] Millivolts = [3500,3579,3646,3671,3717,3751,3778,3811,3859,3922,3989,4067,4186];
    internal static int? Voltage(int mv, byte flags)
    {
        if (mv is < 3000 or > 4350) return null;
        // While externally powered, the terminal voltage can jump even on an empty battery.
        if ((flags & 128) != 0) return (flags & 7) == 1 ? 100 : null;
        return UsbQueries.Interpolate(mv, Millivolts, [0,2,5,10,20,30,40,50,60,70,80,90,100]);
    }

    static async Task<BatteryDevice?> ReadSlot(string path, byte slot, Exchange send)
    {
        byte sequence = 0;
        async Task<byte[]?> Call(byte feature, int function, int first = 0, int second = 0)
        {
            byte tag = (byte)((function << 4) | ++sequence);
            var request = new byte[20];
            request[0] = 0x11;
            request[1] = slot;
            request[2] = feature;
            request[3] = tag;
            request[4] = (byte)first;
            request[5] = (byte)second;
            var reply = await send(request, b => b.Length == 20 && b[0] == 0x11 && b[1] == slot &&
                (b[2] == feature && b[3] == tag || b[2] == 255 && b[3] == feature && b[4] == tag), 180);
            return reply == null || reply[2] == 255 ? null : reply;
        }

        async Task<byte> Lookup(int id)
        {
            var reply = await Call(0, 0, id >> 8, id & 255);
            return reply == null || reply[4] == 255 ? (byte)0 : reply[4];
        }

        byte identity = await Lookup(5);
        if (identity == 0) return null;
        var type = await Call(identity, 2);
        if (type == null || type[4] is not (0 or 2 or 3 or 5)) return null;
        var kind = type[4] is 0 or 2 ? DeviceKind.Keyboard : DeviceKind.Mouse;
        bool estimated = false;
        int? level = null;
        byte unified = await Lookup(0x1004);
        if (unified != 0)
        {
            var caps = await Call(unified, 0);
            if (caps != null && ((caps[5] & 2) != 0 || (caps[4] & 15) != 0))
            {
                var status = await Call(unified, 1);
                if (status != null && status[6] <= 3)
                {
                    if ((caps[5] & 2) != 0 && status[4] <= 100) level = status[4];
                    else if ((caps[4] & status[5]) == status[5])
                    {
                        level = status[5] switch { 1 => 5, 2 => 20, 4 => 60, 8 => 100, _ => null };
                        estimated = level.HasValue;
                    }
                }
            }
        }
        else
        {
            byte battery = await Lookup(0x1000);
            if (battery != 0)
            {
                var status = await Call(battery, 0);
                if (status != null && status[4] is > 0 and <= 100 && status[6] <= 4) level = status[4];
            }
            else
            {
                byte voltage = await Lookup(0x1001);
                if (voltage == 0) return null;
                var reading = await Call(voltage, 0);
                if (reading != null) level = Voltage((reading[4] << 8) | reading[5], reading[6]);
                estimated = true;
            }
        }

        string name = "";
        var length = await Call(identity, 0);
        if (length != null && length[4] is > 0 and <= 64)
        {
            byte[] utf8 = new byte[length[4]];
            for (int offset = 0; offset < utf8.Length; offset += 16)
            {
                var chunk = await Call(identity, 1, offset);
                if (chunk == null) break;
                Array.Copy(chunk, 4, utf8, offset, Math.Min(16, utf8.Length - offset));
                if (offset + 16 >= utf8.Length)
                    name = InputIdentity.Model(Encoding.UTF8.GetString(utf8).TrimEnd('\0'));
            }
        }
        // Receiver slots may be re-paired. A model change must not inherit a level.
        return new($"{path}|{slot}|{kind}|{name}", name, kind, level, Connection.Receiver, Estimated: estimated);
    }
}
