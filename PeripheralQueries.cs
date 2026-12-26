namespace DenoBattery;

static partial class UsbQueries
{
    static async Task<int?> OtherWireless(UsbTarget d, Exchange send)
    {
        Task<byte[]?> Ask(byte[] packet, Func<byte[],bool> match) => send(packet, match, 650);
        byte[]? r;
        switch (d.Profile.Protocol)
        {
            case BatteryProtocol.Jabra:
                byte peer = d.Profile.Cable ? (byte)8 : (byte)4;
                byte transaction = NextId();
                r = await Ask(Frame(64,5,peer,0,transaction,0x46,0x12,2), b => b.Length == 64 &&
                    Starts(b,5,0,peer,transaction) && b[4] >= 0xc8 && b[5] == 0x12 && b[6] == 2 && b[8] <= 100);
                return r?[8];
            case BatteryProtocol.Nano8K:
                r = await Ask(Frame(d.Port.Feature,0,0x82), b => b.Length >= 11 && b[0] == 0x82 &&
                    b[9] != 0 && (b[8] & 127) is >= 1 and <= 100);
                return r == null ? null : r[8] & 127;
            case BatteryProtocol.Msi:
                r = await Ask(Frame(65,0,15,32), b => b.Length == 65 && Starts(b,0,15,32) &&
                    (b[15] & 127) is >= 1 and <= 100);
                return r == null ? null : r[15] & 127;
            case BatteryProtocol.Hs6219:
                // The second slot is not the mouse. Ignore transient 00 80 and offline reports.
                r = await send(Frame(16,0x0e,0x20), b => b.Length == 32 && Starts(b,0x0e,0x20) &&
                    (b[9] & 0x80) != 0 && (b[8] & 127) is > 0 and <= 100, 900);
                return r == null ? null : r[8] & 127;
            case BatteryProtocol.Hs6209:
                // 0043 can return a plausible status that disagrees with the battery.
                // Keep this receiver on standard HID and Windows properties only.
                if (d.Code == "2B89:0043") return null;
                // B5 05 and unsolicited B5 67 carry link state, never a percentage.
                r = await send(Frame(8,0xb5,1), b => b.Length == 8 && Starts(b,0xb5,1,1) &&
                    (b[3] & 127) is >= 1 and <= 100, 900);
                return r == null ? null : r[3] & 127;
            case BatteryProtocol.Sprime:
                r = await Ask(Frame(32,5,0x15,0,0,1), b => b.Length == 32 && Starts(b,5,0x15) &&
                    b[9] <= 100 && (d.Profile.Cable || b[12] != 0) && b.Skip(5).Any(x => x != 0));
                if (r == null) return null;
                bool full = d.Code is "1915:AE1C" or "1915:AE11" ? r[9] == 0 : r[11] != 0;
                return full ? 100 : r[9];
            case BatteryProtocol.Ninjutso:
                r = await Ask(Frame(16,6,0x13,0,0,1), b => b.Length == 16 && Starts(b,6,0x13) && b[8] == 1);
                if (r == null) return null;
                r = await Ask(Frame(16,6,0x12,0,0,1), b => b.Length == 16 && Starts(b,6,0x12) &&
                    b[8] is > 0 and <= 100);
                return r?[8];
            case BatteryProtocol.Delux:
                r = await Ask(Frame(33,12,1,32,0,NextId()), b => b.Length == 33 && b[0] == 12 && b[2] == 32 &&
                    (d.Profile.Cable || b[6] != 0) && b[18] <= 100 && (b[18] != 0 || b[19] == 2));
                return r == null ? null : r[19] == 2 ? 100 : r[18];
            case BatteryProtocol.Dareu:
                int slot = 0;
                if (!d.Profile.Cable)
                {
                    r = await Ask(Frame(65,10,0,6,0,160), b => b.Length == 65 && b[0] == 10 && b[1] == 2 &&
                        b[3] == 0 && b[4] == 160 && b[7] <= 5);
                    if (r == null) return null;
                    int pid = d.Profile.Kind == DeviceKind.Keyboard ? 0x0046 : 0x1148;
                    for (int i = 0; i < r[7]; i++)
                    {
                        int pos = 8 + i * 3;
                        if (r[pos] == 0 || (r[pos+1] << 8 | r[pos+2]) != pid) continue;
                        if (slot != 0) return null;
                        slot = i + 1;
                    }
                    if (slot == 0) return null;
                }
                r = await Ask(Frame(65,10,(byte)(slot << 4),4,7,128), b => b.Length == 65 && b[0] == 10 &&
                    (b[1] & 15) == 2 && (b[1] >> 4 == 0 || b[1] >> 4 == slot) && b[3] == 7 && b[4] == 128);
                if (r == null) return null;
                int max = r[9] == 0 ? 100 : r[9];
                return r[8] <= max ? (r[8] * 100 + max / 2) / max : null;
            case BatteryProtocol.Moondrop:
                r = await Ask(Frame(64,75,128,39,0), b => b.Length == 64 &&
                    Starts(b,75,128,39,6,0,0,0,0,1) && b[9] <= 100);
                return r?[9];
            case BatteryProtocol.McAudio:
                r = await Ask(Frame(64,85,170,1,0,1,0,1,11), b =>
                {
                    if (b.Length != 64 || !Starts(b,85,170,1) || b[3] > 1 || b[4] is < 3 or > 56 ||
                        b[5] != 0 || !(b[6] == 1 && b[7] == 11 || b[6] == 4 && b[7] == 34)) return false;
                    int end = 7 + b[4];
                    return b[end] == (b[3] == 0 ? 0 : Xor(b,3,end)) && b[8] != 0 && (b[9] & 127) <= 100;
                });
                return r == null ? null : r[9] & 127;
            case BatteryProtocol.Sc580:
                r = await Ask(Frame(33,0,48,0,1), b => b.Length == 33 && Starts(b,0,48,0) &&
                    b[5] == 'M' && b[6] == '1' && b[7] == '3' && b[8] == '7' &&
                    b[15] != 0 && b[14] <= 100 && (b.Skip(5).Take(27).Sum(x => (int)x) & 255) == b[32]);
                return r?[14];
            case BatteryProtocol.Evision:
                if (d.Code == "320F:5088" && d.Port.Duplex(64) &&
                    d.Profile.Model.ToUpperInvariant() is "WIRELESS GAMING KEYBOARD" or "RAINY 75")
                {
                    // These receivers answer only in short windows. Stop at the first status frame.
                    var query = Frame(64,4,0,0,26,6);
                    for (int i = 0; i < 10; i++)
                    {
                        r = await send(query, b => b.Length == 64 && Starts(b,4,0,0,26,6,0,0,0) &&
                            b[8] <= 100 && b[9] <= 2, 150);
                        if (r != null) return r[8] == 0 ? null : r[8];
                    }
                    return null;
                }
                byte seq = NextId();
                bool vgn = d.Profile.Model.StartsWith("VGN ",StringComparison.OrdinalIgnoreCase) ||
                    d.Profile.Model.StartsWith("VXE ",StringComparison.OrdinalIgnoreCase);
                r = await send(Frame(d.Port.Output,4,seq,0,26,vgn ? (byte)6 : (byte)0),
                    b => b.Length == d.Port.Input && Starts(b,4,seq,0,26) && b[5] == 0 && b[6] == 0 &&
                        b[7] < 0xfe && b[8] is > 0 and <= 100 && b[9] <= 2, 2500);
                return r?[8];
            default: return null;
        }
    }
}
