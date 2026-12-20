namespace DenoBattery;

// These three collections must come from the same physical USB parent.
sealed record OmniTarget(string HardwareCode, UsbProfile Receiver, HidPort Primary,
    HidPort? Pairs, HidPort? Mouse, HidPort? Keyboard) : UsbTarget(HardwareCode, Receiver, Primary)
{
    internal static OmniTarget? Match(string code, UsbProfile profile, HidPort[] ports)
    {
        HidPort? Channel(int page, int collection)
        {
            var matches = ports.Where(p => p.Is(page, 1) && p.Duplex(64) && p.Feature == 0 &&
                p.Path.IndexOf($"&mi_02&col{collection:00}#", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        var pairs = Channel(0xff02, 1);
        var keyboard = Channel(0xff00, 2);
        var mouse = Channel(0xff01, 3);
        if (mouse == null && (pairs == null || keyboard == null)) return null;
        return new(code, profile, pairs ?? mouse!, pairs, mouse, keyboard);
    }
}

static partial class UsbQueries
{
    static (DeviceKind Kind, string Model)? OmniModel(int id) => id switch
    {
        0x1a94 => (DeviceKind.Mouse, "ROG Harpe Ace Aim Lab Edition"),
        0x1b65 => (DeviceKind.Mouse, "ROG Harpe Ace Mini"),
        0x1c0e => (DeviceKind.Mouse, "ROG Keris II Origin"),
        0x1d4e => (DeviceKind.Mouse, "ROG Keris II Origin KJP"),
        0x1ad7 => (DeviceKind.Mouse, "ROG Strix Impact III Wireless"),
        0x1a72 => (DeviceKind.Mouse, "ROG Gladius III Aimpoint"),
        0x1a68 or 0x1a6a => (DeviceKind.Mouse, "ROG Keris Wireless Aimpoint"),
        0x1b1a or 0x1b18 => (DeviceKind.Mouse, "ROG Keris II Ace"),
        0x1b68 or 0x1b69 => (DeviceKind.Mouse, "ROG Harpe Ace Extreme"),
        0x1a85 => (DeviceKind.Keyboard, "ROG Azoth"),
        0x1c25 => (DeviceKind.Keyboard, "ROG Azoth X"),
        0x1b42 => (DeviceKind.Keyboard, "ROG Azoth Extreme"),
        0x1da4 => (DeviceKind.Keyboard, "ROG Azoth Extreme Edition 20"),
        0x1cf1 => (DeviceKind.Keyboard, "ROG Azoth Extreme SE"),
        0x1ab0 => (DeviceKind.Keyboard, "ROG Strix Scope II 96 Wireless"),
        0x1b7a => (DeviceKind.Keyboard, "ROG Strix Scope II 96 RX Wireless"),
        0x1b06 => (DeviceKind.Keyboard, "ROG Falchion RX Low Profile"),
        0x1cea or 0x1e5d => (DeviceKind.Keyboard, "ROG Strix Morph 96 Wireless"),
        _ => null
    };

    internal static async Task<BatteryDevice[]> ReadOmni(OmniTarget receiver,
        Func<UsbTarget, byte[], Func<byte[],bool>, Task<byte[]?>> send)
    {
        int mouseId = 0, keyboardId = 0;
        if (receiver.Pairs != null)
        {
            var pairs = await send(receiver, Frame(64, 1, 0xa0, 0, 0),
                b => b.Length == 64 && Starts(b, 1, 0xa0));
            if (pairs != null)
            {
                for (int offset = 5; offset + 3 < pairs.Length; offset += 4)
                {
                    int pid = pairs[offset] | pairs[offset + 1] << 8;
                    if (pid == 0) break;
                    switch (OmniModel(pid)?.Kind)
                    {
                        case DeviceKind.Mouse: mouseId = pid; break;
                        case DeviceKind.Keyboard: keyboardId = pid; break;
                    }
                }
            }
        }

        var devices = new List<BatteryDevice>();
        async Task ReadChannel(HidPort port, int pid, DeviceKind kind, byte report, byte command, int index)
        {
            var request = Frame(64, report, 0x12, command);
            var response = await send(receiver with { Port = port }, request, b => b.Length == 64 &&
                (Starts(b, report, 0xff, 0xaa) || Starts(b, report, 0x12, command)));
            // Mouse standby reports zero. A bare echo is not a keyboard reading either.
            int? level = response != null && response[1] == 0x12 && response[index] <= 100 &&
                (response[index] > 0 || kind == DeviceKind.Keyboard && !response.SequenceEqual(request))
                ? response[index] : null;
            if (pid == 0 && level == null) return;
            string name = OmniModel(pid)?.Model ?? receiver.Profile.Model;
            devices.Add(new($"{port.Path}:{pid:X4}", name, kind, level, Connection.Receiver));
        }

        // Mouse channel has a fixed layout. Keyboard offsets depend on the paired model.
        if (receiver.Mouse != null)
            await ReadChannel(receiver.Mouse, mouseId, DeviceKind.Mouse, 3, 7, 5);
        if (keyboardId != 0 && receiver.Keyboard != null)
            await ReadChannel(receiver.Keyboard, keyboardId, DeviceKind.Keyboard, 2, 1, keyboardId == 0x1b06 ? 11 : 6);
        return devices.ToArray();
    }
}
