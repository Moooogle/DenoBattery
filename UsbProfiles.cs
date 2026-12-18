namespace DenoBattery;

// A VID/PID narrows discovery. Only a matching top-level collection can create
// a query. No wildcard writes to keyboards, mice, or other vendor interfaces.
enum BatteryProtocol
{
    BitMouse, Compx, Areson, AresonSteps, Rapoo, Solakaka, Sonix, F99, ByKeyboard,
    Vgn, MonsGeek, Haste, Haste2, V9, A7, NearLink, L7Mix, Eweadn, K7, MHub, G3, HidPlus, Razer
}

record HidPort(string Path, int Page, int Usage, int Input, int Output, int Feature, string Product = "")
{
    public bool Is(int page, int usage) => Page == page && Usage == usage;
    public bool Duplex(int length) => Input == length && Output == length;
    public bool Interface(int index) => Path.IndexOf($"&mi_{index:X2}", StringComparison.OrdinalIgnoreCase) >= 0;
}

record UsbProfile(BatteryProtocol Protocol, string Model, DeviceKind Kind = DeviceKind.Mouse, bool Cable = false);
record UsbTarget(string Code, UsbProfile Profile, HidPort Port, HidPort? Listener = null)
{
    public bool Passive => Profile.Protocol is BatteryProtocol.Rapoo or BatteryProtocol.Solakaka;
    public bool Feature => Profile.Protocol is BatteryProtocol.MonsGeek or BatteryProtocol.L7Mix
        or BatteryProtocol.Eweadn or BatteryProtocol.K7 or BatteryProtocol.Razer || Listener != null;
    public BatteryDevice Reading(int? level)
    {
        var name = Profile.Model;
        if (name.Length == 0 && Port.Product.IndexOf("dongle", StringComparison.OrdinalIgnoreCase) < 0 &&
            Port.Product.IndexOf("receiver", StringComparison.OrdinalIgnoreCase) < 0)
            name = InputIdentity.Model(Port.Product);
        // A dedicated Razer receiver identifies the model even when the mouse sleeps.
        return new(Port.Path, level.HasValue || Profile.Protocol == BatteryProtocol.Razer ? name : "",
            Profile.Kind, level, Connection.Receiver);
    }
}

static class UsbProfiles
{
    private static readonly Dictionary<string, UsbProfile> Profiles = Create();
    public static IEnumerable<string> Codes => Profiles.Keys;
    public static string? Identify(string path) =>
        HardwareId(path) is string code && Profiles.ContainsKey(code) ? code : null;

    public static string? RazerModel(string? code) =>
        code != null && Profiles.TryGetValue(code, out var profile) && profile.Protocol == BatteryProtocol.Razer
            ? profile.Model : null;

    public static string? HardwareId(string path)
    {
        int pos = path.IndexOf("vid_", StringComparison.OrdinalIgnoreCase);
        if (pos < 0 || path.Length < pos + 17 ||
            (path.Length > pos + 17 && !"&#\\".Contains(path[pos + 17])) ||
            string.Compare(path, pos + 8, "&pid_", 0, 5, StringComparison.OrdinalIgnoreCase) != 0) return null;
        var code = (path.Substring(pos + 4, 4) + ":" + path.Substring(pos + 13, 4)).ToUpperInvariant();
        return code.All(c => c == ':' || Uri.IsHexDigit(c)) ? code : null;
    }

    static Dictionary<string, UsbProfile> Create()
    {
        var result = new Dictionary<string, UsbProfile>();
        void Add(BatteryProtocol protocol, string ids, string name = "", DeviceKind kind = DeviceKind.Mouse)
        {
            // A trailing + indicates the separate USB cable identity.
            foreach (var id in ids.Split(' '))
                result.Add(id.TrimEnd('+'), new(protocol, name, kind, id.EndsWith("+")));
        }
        Add(BatteryProtocol.BitMouse, "373B:124F 373B:1155", "ATK Zero");
        Add(BatteryProtocol.BitMouse, "373B:1216 373B:12CD");
        Add(BatteryProtocol.Razer, "1532:00B7", "Razer DeathAdder V3 Pro");
        Add(BatteryProtocol.Razer, "1532:00BF", "Razer DeathAdder V4 Pro");
        Add(BatteryProtocol.Razer, "1532:00A6", "Razer Viper V2 Pro");
        Add(BatteryProtocol.Razer, "1532:00B8", "Razer Viper V3 HyperSpeed");
        Add(BatteryProtocol.Razer, "1532:00C1", "Razer Viper V3 Pro");
        Add(BatteryProtocol.Razer, "1532:00DF", "Razer Viper V3 Pro SE");
        Add(BatteryProtocol.Razer, "1532:00AB", "Razer Basilisk V3 Pro");
        Add(BatteryProtocol.Razer, "1532:00B9", "Razer Basilisk V3 X HyperSpeed");
        Add(BatteryProtocol.HidPlus, "046D:C52B 046D:C532 046D:C548 046D:C539 046D:C53A 046D:C53F 046D:C541 046D:C547 046D:C54D 046D:C54F");
        Add(BatteryProtocol.Compx, "3554:F508 3554:F507+ 3710:5406 3710:3414+ 3554:F58C+ 35BB:D017");
        Add(BatteryProtocol.Compx, "3554:F55D", "Redragon M916 Pro");
        Add(BatteryProtocol.Compx, "3554:F5D5", "Taidu TSG808");
        Add(BatteryProtocol.Compx, "3554:F527 35BB:D3FB 35BB:D3FA+ 35BB:D3FC+ 35BB:D3FD+");
        Add(BatteryProtocol.Compx, "3554:F512", "Chimera V2");
        Add(BatteryProtocol.Compx, "373B:104D 373B:103F+", "VXE Mad R");
        Add(BatteryProtocol.Compx, "373B:1085 3554:F58F+", "VXE R1 SE+");
        Add(BatteryProtocol.Compx, "3554:F58A 373B:1272+", "VXE R1 Pro");
        Add(BatteryProtocol.Compx, "260D:1154", "DAREU A950 Wing");
        Add(BatteryProtocol.Compx, "260D:1114 260D:1143+", "Zenith Pro");
        Add(BatteryProtocol.Compx, "1B1C:2B2A 1B1C:2B34");
        Add(BatteryProtocol.AresonSteps, "25A7:FA07 25A7:FA08");
        Add(BatteryProtocol.Areson, "25A7:FA7C 25A7:FA7B+");
        Add(BatteryProtocol.Areson, "260D:1074 260D:1090+", "DAREU EM901X");
        Add(BatteryProtocol.Rapoo, "24AE:1417 24AE:4617+", "Rapoo VT3 Max");
        Add(BatteryProtocol.Rapoo, "24AE:1414 24AE:4614+", "Rapoo VT9");
        Add(BatteryProtocol.Solakaka, "04F3:026F 04F3:026E+", "Solakaka SM809 Pro");
        Add(BatteryProtocol.Haste, "03F0:028E 03F0:048E+", "HyperX Pulsefire Haste");
        Add(BatteryProtocol.Haste2, "03F0:0AB5", "HyperX Haste 2 Core");
        Add(BatteryProtocol.Haste2, "03F0:0F98 03F0:0D97+", "HyperX Pulsefire Haste 2");
        Add(BatteryProtocol.NearLink, "369B:0024 369B:0114 369B:0134");
        Add(BatteryProtocol.L7Mix, "248A:FF4C 248A:FF4E+", "Machenike L7 Mix");
        Add(BatteryProtocol.Eweadn, "372E:1026 372E:1033 372E:103D 372E:1055 372E:1029+ 372E:1027+ 372E:105E+ 372E:108D+");
        Add(BatteryProtocol.K7, "3837:1001", "MCHOSE K7 Ultra");
        Add(BatteryProtocol.K7, "3837:100C 3837:100B 3837:1009");
        Add(BatteryProtocol.MHub, "3837:1014 3837:1018 3837:1016 3837:102C 3837:102D 3837:4028+");
        Add(BatteryProtocol.MHub, "3837:1015", "MCHOSE K87 V3", DeviceKind.Keyboard);
        Add(BatteryProtocol.G3, "3837:4245", "MCHOSE G3 V2");
        Add(BatteryProtocol.V9, "3837:600A", "MCHOSE V9 Turbo+", DeviceKind.Earbuds);
        Add(BatteryProtocol.V9, "3837:6009 3837:600D 291D:385D", "", DeviceKind.Earbuds);
        Add(BatteryProtocol.A7, "38A6:0001", "AULA A7 Pro", DeviceKind.Earbuds);

        const DeviceKind kb = DeviceKind.Keyboard;
        Add(BatteryProtocol.MonsGeek, "3151:4011", "MonsGeek", kb);
        Add(BatteryProtocol.ByKeyboard, "3554:FA09 41E4:2001", "", kb);
        Add(BatteryProtocol.ByKeyboard, "41E4:2004", "MCHOSE G98 V2", kb);
        Add(BatteryProtocol.Vgn, "258A:0233 258A:024F 258A:027F 258A:027B 258A:01BB 391D:2A01 391D:2A02", "", kb);
        Add(BatteryProtocol.Sonix, "05AC:024F 0C45:FEFE 0C45:FDFD 342D:E479 342D:E489 342D:E411 " +
            "342D:E485 342D:E4BC 342D:E4C2 342D:E407 388D:0003 0DB0:0CA0 36B0:30BD 342D:E51A " +
            "342D:E487 342D:E537 19F5:3245 362D:D028 362D:D030 362D:D101 342D:E49F 0DB0:8A8F " +
            "373B:111F 55D4:0664 FFFE:003D FFFE:0047 373B:1053 6D66:8888 373B:1151 373B:1193 " +
            "373B:11FF 6D66:8572 36B0:3122 342D:E4C5 342D:E471 19F5:32F5 36B0:3035 36B0:3005 " +
            "342D:EA80 36B0:2003 362D:D107", "", kb);
        return result;
    }

    // The caller groups by the physical USB parent, never just by vendor/product.
    public static UsbTarget? Match(string code, HidPort[] ports)
    {
        if (!Profiles.TryGetValue(code, out var profile)) return null;
        bool Accept(HidPort p) => profile.Protocol switch
        {
            // Only MI_00 carries this unnumbered 90-byte feature. MI_01 can
            // expose another mouse collection without a feature report.
            BatteryProtocol.Razer => p.Interface(0) && p.Is(1, 2) &&
                p.Input == 9 && p.Output == 0 && p.Feature == 91,
            BatteryProtocol.HidPlus => p.Duplex(20) && (p.Is(0xff00, 2) || p.Is(0xff43, 0x602)),
            BatteryProtocol.MHub => p.Duplex(64) && p.Is(profile.Kind == DeviceKind.Keyboard ? 0xff80 : 0xff01, 1),
            BatteryProtocol.G3 => p.Is(0xff01, 0x10) && p.Duplex(65) &&
                p.Product.IndexOf("G3", StringComparison.OrdinalIgnoreCase) >= 0,
            BatteryProtocol.BitMouse => p.Is(0xff05, 1) && p.Output == 64 && p.Input is >= 8 and <= 65,
            BatteryProtocol.Compx => p.Is(0xff02, 2) && p.Duplex(17),
            BatteryProtocol.Areson or BatteryProtocol.AresonSteps => p.Is(0xff02, 2) && p.Feature == 17,
            BatteryProtocol.Rapoo => p.Is(0xff00, 2) && (p.Input is 16 or 19 || p.Input == 13 && code == "24AE:1417"),
            BatteryProtocol.Solakaka => p.Is(10, 0) && p.Input == 32,
            BatteryProtocol.Sonix => p.Is(0xff60, 0x61) && p.Duplex(33) && code switch
            {
                "342D:E489" => p.Interface(2),
                "342D:E411" => p.Interface(1),
                "05AC:024F" or "0C45:FEFE" or "0C45:FDFD" or "342D:E479" => p.Interface(3),
                _ => true
            },
            BatteryProtocol.MonsGeek => p.Is(0xffff, 2) && p.Feature == 65,
            BatteryProtocol.ByKeyboard when code == "41E4:2004" =>
                p.Is(0xff02, 2) && p.Duplex(20) && ports.Any(x => x.Is(0xff00, 1)),
            BatteryProtocol.ByKeyboard => (p.Is(0xff04, 2) || p.Is(0xff02, 2)) &&
                p.Duplex(20) && ports.Any(x => x.Is(0xff04, 2)),
            BatteryProtocol.Vgn => p.Is(0xff02, 2) && p.Duplex(20),
            BatteryProtocol.Haste => p.Is(0xff00, 1) && p.Interface(2) && p.Duplex(65),
            BatteryProtocol.Haste2 => p.Is(0xff00, 1) && p.Duplex(64),
            BatteryProtocol.V9 or BatteryProtocol.A7 => (p.Is(0xff90, 1) ||
                code.StartsWith("3837:") && p.Is(0xff82, 1)) &&
                p.Input is >= 4 and <= 65 && p.Output is >= 3 and <= 65,
            BatteryProtocol.NearLink => p.Is(0xffa0, 2) && p.Duplex(64),
            BatteryProtocol.L7Mix => p.Is(0x8c, 1) && p.Duplex(33) && p.Feature == 1001 &&
                p.Interface(profile.Cable ? 2 : 1) && p.Product.Equals("L7 Mix", StringComparison.OrdinalIgnoreCase),
            BatteryProtocol.Eweadn => p.Is(0xff00, 1) && p.Feature == 64,
            BatteryProtocol.K7 => p.Is(0xff01, 1) && p.Feature is 21 or 64 or 65,
            _ => false
        };

        var matches = ports.Where(Accept).ToArray();
        if (matches.Length != 1) return null;
        var port = matches[0];
        if (profile.Protocol is BatteryProtocol.Areson or BatteryProtocol.AresonSteps)
        {
            var inputs = ports.Where(p => p.Is(0xff01, 0) && p.Input == 17).ToArray();
            return inputs.Length == 1 ? new(code, profile, port, inputs[0]) : null;
        }
        if (code == "05AC:024F" && port.Product.Equals("F99 MAX Dongle", StringComparison.OrdinalIgnoreCase))
            profile = new(BatteryProtocol.F99, "AULA F99 MAX", DeviceKind.Keyboard);
        return new(code, profile, port);
    }
}
