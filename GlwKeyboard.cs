namespace DenoBattery;

static partial class UsbProfiles
{
    internal static bool A7Name(string name) => name.Trim().Equals("MCHOSE A7 Pro",StringComparison.OrdinalIgnoreCase);
    internal static bool A7Control(HidPort p) => p.Interface(2) && p.Is(0xff01,1) &&
        p.Duplex(65) && p.Feature==65 && A7Name(p.Product);

    internal static bool GlwControl(HidPort port) => port.Duplex(65) && port.Feature==0 &&
        (port.Product.Trim().ToUpperInvariant() switch {
            "MCHOSE G87 V2 2.4G" => port.Interface(1) && port.Is(1,0),
            "MCHOSE K99 V3 2.4G" => port.Interface(2) && port.Is(0xff31,0x74),
            _ => false
        });

    static string GlwModel(HidPort[] ports)
    {
        var control=ports.FirstOrDefault(GlwControl);
        if (control==null || ports.Any(p=>!string.IsNullOrWhiteSpace(p.Product) &&
            !p.Product.Trim().Equals(control.Product.Trim(),StringComparison.OrdinalIgnoreCase))) return "";
        return control.Interface(2) ? "MCHOSE K99 V3" : "MCHOSE G87 V2";
    }

    internal static UsbTarget? GlwTarget(BatteryDevice device, HidPort[] ports)
    {
        if (device.Name.Length==0 || SharedInput("3837:3033",device.Id,ports) != device)
            return null;
        return new("3837:3033",new(BatteryProtocol.GlwKeyboard,device.Name,DeviceKind.Keyboard),
            ports.Single(GlwControl),InputId:device.Id);
    }
}

static partial class DeviceReader
{
    // Called only for one value cap, zero buttons and a verified 65-byte
    // maximum in each direction. Windows can expose a single fixed usage.
    internal static bool GlwField(BatteryCaps field) => ByteReport(field,0,65) || ByteReport(field,0,2);
}

static partial class UsbQueries
{
    // The short feature report can occupy a maximum-sized Windows buffer.
    // Some receivers complement the payload, never the report number.
    internal static int? A7Level(byte[] b)
    {
        if (b.Length is not (21 or 65) || b[0]!=0x11 || b.Skip(21).Any(x=>x!=0)) return null;
        int mask=b[1]==0xf9 ? 255 : 0;
        int At(int i)=>b[i]^mask;
        if (At(1)!=6 || At(2)!=0x53 || At(3)!=0x52 || At(4)!=0x10 || At(5)!=0 ||
            (At(10)&15)!=9 || At(11)>100) return null;
        return At(11);
    }

    // Read only the active profile. Never repair a profile, change a slot,
    // log the configuration or include any of its contents in diagnostics.
    static async Task<int?> GlwBattery(UsbTarget target, Exchange send)
    {
        if (target.Code != "3837:3033" || !UsbProfiles.GlwControl(target.Port)) return null;
        if (target.Port.Interface(2))
        {
            // K99 V3: read function configuration only. The generic collection
            // can wake the display and command 03 contains static metadata.
            if (target.Profile.Model!="MCHOSE K99 V3") return null;
            var reply=await send(Frame(65,0,0x55,5,0,56,56),b=>b.Length==65 && Starts(b,0,0xaa,5,0) &&
                b[5] is >=33 and <=56 && b[6]==0 && b[7]==0 &&
                (b.Skip(5).Take(4+b[5]).Sum(v=>(int)v)&255)==b[4] &&
                b.Skip(9).Take(b[5]).Any(v=>v!=0) && (b[41]&127)<=100,650);
            return reply==null ? null : reply[41]&127;
        }
        if (target.Profile.Model!="MCHOSE G87 V2") return null;
        Task<byte[]?> Page(byte command, byte offset, byte length)
        {
            var request = Frame(65,0,0x55,command,0,unchecked((byte)(length+offset)),length,offset);
            return send(request,b => b.Length == 65 && Starts(b,0,0xaa,command) &&
                b[5] == length && b[6] == offset && b[7] == 0,650);
        }
        var settings = await Page(4,0,56);
        if (settings == null || settings[9] > 3) return null;
        var slots = settings.Skip(11).Take(4).ToArray();
        int active = settings[9];
        if (slots.All(s => s < 4) && slots.Distinct().Count() == 4) active = slots[active];
        else if (slots.Any(s => s != 0) || settings.Skip(9).All(b => b == 0)) return null;
        byte start = (byte)(64 * active);
        var profile = await Page(5,start,56);
        if (profile == null || profile.Skip(9).All(b => b == 0) ||
            await Page(5,(byte)(start+56),8) == null) return null;
        int level = profile[41] & 0x7f;
        return level <= 100 ? level : null;
    }
}
