namespace DenoBattery;

static partial class DeviceReader
{
    // V HUB selects this exact receiver and FF04:0001, report 08.
    // Derive the transfer length from that collection, never from FF60.
    internal static UsbTarget? DragonflyTarget(BatteryDevice mouse, HidPort[] ports)
    {
        const string model = "Dragonfly F1 V2 Pro+";
        if (mouse.Kind != DeviceKind.Mouse || mouse.Name != "VGN " + model || mouse.Connection != Connection.Dongle ||
            UsbProfiles.SharedInput("391D:1A37", mouse.Id, ports) != mouse ||
            ports.Count(p => p.Is(0xff04,1)) != 1 ||
            ports.Count(p => p.Is(0xff01,1) && p.Duplex(0) && p.Feature == 8) != 1 ||
            ports.Count(p => p.Is(0xff02,1) && p.Input == 4 && p.Output == 0 && p.Feature == 0) != 1) return null;
        var control = ports.Single(p => p.Is(0xff04,1));
        if (!control.Product.Equals(model,StringComparison.OrdinalIgnoreCase)) return null;
        return new("391D:1A37",new(BatteryProtocol.DragonflyStatus,mouse.Name),control,InputId:mouse.Id);
    }

    internal static bool DragonflyField(BatteryCaps field, int size) =>
        size is 21 or 64 && ByteReport(field,8,size);
}

static partial class UsbQueries
{
    // V HUB Web, mouse-uni. Byte 12 is the advertised logical packet size.
    // The first reply includes a unique ID. Never log or store that payload.
    static async Task<int?> DragonflyBattery(UsbTarget target, Exchange send)
    {
        int size = target.Port.Output;
        if (target.Code != "391D:1A37" || !target.Port.Is(0xff04,1) ||
            size is not (21 or 64) || !target.Port.Duplex(size)) return null;
        var hello = await send(Frame(size,8,0xfd,0,0xfa), b =>
            b.Length == size && Starts(b,8,0xfd,0) && b[12] >= 10 &&
            Sum(b,14) == 255,1000);
        if (hello == null) return null;
        var status = await send(Frame(size,8,2,0,0,0,0xf5), b =>
            b.Length == size && Starts(b,8,2,0) && (b[3] & 0x10) == 0 &&
            b[4] == 4 && Sum(b,10) == 255,1000);
        if (status == null || status[6] != 1) return null;
        int percent = status[7] & 127;
        return percent is > 0 and <= 100 ? percent : null;
    }
}
