using System.Text;

namespace DenoBattery;

// HID++ 2.0 long reports. A feature number is resolved independently in
// each slot for each poll. It must never be reused across paired devices.
static class HidPlus
{
    public static async Task<BatteryDevice[]> Read(UsbTarget device, Exchange send)
    {
        int slots = device.Code is "046D:C52B" or "046D:C532" or "046D:C548" ? 6 : 1;
        var found = new List<BatteryDevice>();
        for (byte slot = 1; slot <= slots; slot++)
        {
            if (await ReadSlot(device.Port.Path, slot, send) is { } d) found.Add(d);
        }
        return found.ToArray();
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
        if (type == null || type[4] is not (0 or 3 or 5)) return null;
        var kind = type[4] == 0 ? DeviceKind.Keyboard : DeviceKind.Mouse;
        int? level = null;
        byte unified = await Lookup(0x1004);
        if (unified != 0)
        {
            var caps = await Call(unified, 0);
            if (caps != null && (caps[5] & 2) != 0)
            {
                var status = await Call(unified, 1);
                if (status != null && status[4] <= 100 && status[6] <= 3) level = status[4];
            }
        }
        else
        {
            byte battery = await Lookup(0x1000);
            if (battery == 0) return null;
            var status = await Call(battery, 0);
            if (status != null && status[4] is > 0 and <= 100 && status[6] <= 4) level = status[4];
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
        return new($"{path}|{slot}|{kind}|{name}", name, kind, level, Connection.Receiver);
    }
}
