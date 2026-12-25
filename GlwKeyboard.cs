namespace DenoBattery;

static partial class UsbProfiles
{
    static bool GlwName(HidPort port) =>
        port.Product.Trim().Equals("MCHOSE G87 V2 2.4G",StringComparison.OrdinalIgnoreCase);

    internal static bool GlwControl(HidPort port) => port.Interface(1) && port.Is(1,0) &&
        port.Duplex(65) && port.Feature == 0 && GlwName(port);

    internal static UsbTarget? GlwTarget(BatteryDevice device, HidPort[] ports)
    {
        if (device.Name != "MCHOSE G87 V2" || SharedInput("3837:3033",device.Id,ports) != device)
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
    // Read only the active profile. Never repair a profile, change a slot,
    // log the configuration or include any of its contents in diagnostics.
    static async Task<int?> GlwBattery(UsbTarget target, Exchange send)
    {
        if (target.Code != "3837:3033" || !UsbProfiles.GlwControl(target.Port)) return null;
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
