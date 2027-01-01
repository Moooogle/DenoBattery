namespace DenoBattery;

// A VID/PID narrows discovery. Only a matching top-level collection can create
// a query. No wildcard writes to keyboards, mice, or other vendor interfaces.
enum BatteryProtocol
{
    BitMouse, Compx, Areson, AresonSteps, Rapoo, Solakaka, Sonix, F99, ByKeyboard,
    Vgn, MonsGeek, Haste, Haste2, V9, A7, NearLink, L7Mix, Eweadn, K7, MHub, G3, HidPlus, Razer,
    Centurion, Avnera, BlackShark, BlackSharkX, SharkPa, WlMouse, Finalmouse, Bragi, CorsairVoid,
    Aerox, Rival, NovaPro, Nova, Arctis, Cloud3, Cloud3S, Cloud2, CloudAlpha, Stinger, StandardHid,
    Msi, Hs6209, Sprime, Ninjutso, Delux, Dareu, Sc580, Hero68, Evision, Nano8K, Moondrop, McAudio, Jabra, Rawm,
    LeobogGm3, RogOmni, MchoseG87, EposH3, Yjx, XcMouse, XcFeature, Fa65, Mk71, AulaWired,
    Hs6219, Lingbao, HfdKeyboard, DragonflyStatus, InphicSle, BetopKp70C, ByPush, GlwKeyboard, SonixRadio, MchoseA7Pro, Semico
}

record HidPort(string Path, int Page, int Usage, int Input, int Output, int Feature, string Product = "")
{
    internal bool B98Receiver { get; init; }
    internal ushort RadioRevision { get; init; }
    internal bool SonixRadio => RadioRevision == 0x0138 && Is(0xff60,0x61) && Duplex(33) &&
        Feature == 0 && Product == "2.4G Dongle" &&
        Path.StartsWith(@"\\?\hid#vid_0c45&pid_fefe&mi_03#",StringComparison.OrdinalIgnoreCase);
    public bool Is(int page, int usage) => Page == page && Usage == usage;
    public bool Duplex(int length) => Input == length && Output == length;
    public bool Interface(int index) => Path.IndexOf($"&mi_{index:X2}", StringComparison.OrdinalIgnoreCase) >= 0;
}

record UsbProfile(BatteryProtocol Protocol, string Model, DeviceKind Kind = DeviceKind.Mouse, bool Cable = false);
record UsbTarget(string Code, UsbProfile Profile, HidPort Port, HidPort? Listener = null, HidPort? ShortPort = null,
    string? InputId = null, bool StandardInput = false, bool LingbaoLayout = false)
{
    public bool Passive => Profile.Protocol is BatteryProtocol.Rapoo or BatteryProtocol.Solakaka or BatteryProtocol.Fa65
        or BatteryProtocol.InphicSle or BatteryProtocol.ByPush or BatteryProtocol.Semico;
    public bool UseNotifications(bool interactive) =>
        Profile.Protocol is BatteryProtocol.InphicSle or BatteryProtocol.ByPush ||
        interactive && (Profile.Protocol == BatteryProtocol.Rapoo && Code == "24AE:1462" ||
            Profile.Protocol==BatteryProtocol.Semico && Code=="1A2C:8FFF");
    public bool Feature => Profile.Protocol is BatteryProtocol.MonsGeek or BatteryProtocol.L7Mix
        or BatteryProtocol.Eweadn or BatteryProtocol.K7 or BatteryProtocol.Razer or BatteryProtocol.Avnera
        or BatteryProtocol.BlackSharkX or BatteryProtocol.WlMouse or BatteryProtocol.Stinger
        or BatteryProtocol.Sprime or BatteryProtocol.Ninjutso or BatteryProtocol.Delux or BatteryProtocol.Dareu
        or BatteryProtocol.LeobogGm3 or BatteryProtocol.MchoseG87 or BatteryProtocol.XcFeature
        or BatteryProtocol.AulaWired or BatteryProtocol.MchoseA7Pro || Listener != null;
    public BatteryDevice Reading(int? level)
    {
        var name = Profile.Model;
        if (Code == "24AE:1462" && Profile.Protocol == BatteryProtocol.Rapoo)
            return new(Port.Path,level.HasValue ? name : "Rapoo",DeviceKind.Mouse,level,
                Connection.Receiver,ShowReceiver:!level.HasValue);
        if (Profile.Protocol == BatteryProtocol.SonixRadio)
            // The paired product ID 8006 also appears in other keyboard families.
            return new(Port.Path,"",DeviceKind.Keyboard,
                level,Connection.Receiver,ShowReceiver:!level.HasValue);
        if (Profile.Protocol == BatteryProtocol.BetopKp70C)
            return new(InputId ?? Port.Path,name,DeviceKind.Gamepad,level,Connection.Device);
        if (Profile.Protocol == BatteryProtocol.InphicSle)
            return new(Port.Path,name,DeviceKind.Mouse,level,Connection.Receiver,ShowReceiver: !level.HasValue);
        if (Profile.Protocol is BatteryProtocol.GlwKeyboard or BatteryProtocol.MchoseA7Pro or BatteryProtocol.Semico)
            return new(InputId ?? Port.Path,name,Profile.Kind,level,Connection.Receiver,ShowReceiver: !level.HasValue);
        if (Profile.Protocol == BatteryProtocol.DragonflyStatus)
            return new(InputId ?? Port.Path,name,DeviceKind.Mouse,level,Connection.Receiver,ShowReceiver: !level.HasValue);
        if (Profile.Protocol is BatteryProtocol.ByPush or BatteryProtocol.Hs6219 or BatteryProtocol.Lingbao or BatteryProtocol.HfdKeyboard ||
            (Code == "0C45:FEFE" && Profile.Protocol == BatteryProtocol.Sonix))
            return new(Port.Path,name,Profile.Kind,level,Connection.Receiver,ShowReceiver: !level.HasValue);
        if (Code is "3554:FB35" or "3554:FB36")
        {
            if (Port.Product.Trim().ToUpperInvariant() is "AULA V3 PRO" or "AULA V3PRO")
                name = "AULA V3 Pro";
            var connection = Profile.Cable && !level.HasValue ? Connection.Usb : Connection.Receiver;
            return new(Port.Path,name,DeviceKind.Mouse,level,connection,ShowReceiver: !Profile.Cable && !level.HasValue);
        }
        if (Code == "3554:FA09" && Profile.Protocol == BatteryProtocol.ByKeyboard && level == null)
            return new(Port.Path, name, DeviceKind.Keyboard, null, Connection.Receiver, ShowReceiver:true);
        if (Profile.Protocol == BatteryProtocol.MchoseG87)
            return new(Port.Path, name, DeviceKind.Keyboard, level, level.HasValue ? Connection.Device : Connection.Usb);
        if (Profile.Protocol == BatteryProtocol.EposH3 && Profile.Cable)
            return new(Port.Path, name, DeviceKind.Earbuds, level, level.HasValue ? Connection.Device : Connection.Usb);
        // Keep receiver identity separate from radio link status. A missing
        // sample must still go through normal retries and history expiry.
        if (Code == "291D:385D" && Profile.Protocol == BatteryProtocol.V9)
            return new(Port.Path, UsbProfiles.MchoseHeadset(Port.Product) ?? "", DeviceKind.Earbuds, level,
                Connection.Receiver, ShowReceiver: !level.HasValue);
        if (Code == "320F:5088" && Profile.Protocol == BatteryProtocol.Evision && !level.HasValue)
            return new(Port.Path, name, DeviceKind.Keyboard, null, Connection.Receiver, ShowReceiver: true);
        if (name.Length == 0 && Port.Product.IndexOf("dongle", StringComparison.OrdinalIgnoreCase) < 0 &&
            Port.Product.IndexOf("receiver", StringComparison.OrdinalIgnoreCase) < 0)
            name = InputIdentity.Model(Port.Product);
        // Older releases cached a link flag under the bare HS6209 interface path.
        var id = Profile.Protocol == BatteryProtocol.Hs6209 ? Port.Path + ":status01" : Port.Path;
        return new(id, level.HasValue || Profile.Protocol is BatteryProtocol.Razer or BatteryProtocol.LeobogGm3
            or BatteryProtocol.Evision or BatteryProtocol.Rapoo or BatteryProtocol.Yjx ? name : "",
            Profile.Kind, level, Connection.Receiver);
    }
}

static partial class UsbProfiles
{
    private static readonly Dictionary<string, UsbProfile> Profiles = Create();
    public static IEnumerable<string> Codes => Profiles.Keys;
    public static string? Identify(string path) =>
        HardwareId(path) is string code && Profiles.ContainsKey(code) ? code : null;

    public static string? RazerModel(string? code) =>
        code != null && Profiles.TryGetValue(code, out var profile) && profile.Protocol == BatteryProtocol.Razer
            ? profile.Model : null;

    public static bool IsCable(string? code) => code != null && Profiles.TryGetValue(code, out var p) && p.Cable;

    internal static string? MchoseHeadset(string product) => product.Trim().ToUpperInvariant() switch
    {
        "MCHOSE V9 PRO" => "MCHOSE V9 PRO",
        "MCHOSE G9 PRO" => "MCHOSE G9 PRO",
        "MCHOSE S9 PRO" => "MCHOSE S9 PRO",
        "MCHOSE G9" => "MCHOSE G9",
        "MCHOSE V9" => "MCHOSE V9",
        _ => null
    };

    // Older BLK P1 models share the VID/PID and control interface with V9 PRO
    // but have no battery command. Never open them for a status request.
    internal static BatteryDevice? FixedHeadset(string code, HidPort[] ports)
    {
        if (code != "291D:385D") return null;
        var port = ports.FirstOrDefault(p => MchoseHeadset(p.Product) is "MCHOSE S9 PRO" or "MCHOSE G9" or "MCHOSE V9");
        return port == null ? null : new(port.Path, MchoseHeadset(port.Product)!, DeviceKind.Earbuds, null, Connection.Dongle);
    }

    // This variant lacks the FFEF interface. Its collections identify the
    // keyboard receiver, but do not select a model-specific query.
    internal static BatteryDevice? KeyboardReceiver(string code, HidPort[] ports)
    {
        bool One(int page, int usage, int input, int output, int feature = 0) =>
            ports.Count(p => p.Is(page,usage) && p.Input == input && p.Output == output && p.Feature == feature) == 1;
        // 05AC:024F is also used by unrelated wireless dongles. The 520-byte
        // keyboard layout alone does not identify a model or authorize writes.
        if (code == "05AC:024F" && One(1,6,9,2,65) && One(1,6,16,0) && One(1,2,8,0) &&
            One(0xff00,1,0,0,520) && One(0xff00,1,0,0,6) && One(0xff00,1,4,0) &&
            !ports.Any(p => p.Page is 0xff60 or 0xff02 or 0xff04))
        {
            var keys = ports.Single(p => p.Is(1,6) && p.Feature == 65 && p.Input == 9 && p.Output == 2);
            return new(keys.Path,"",DeviceKind.Keyboard,null,Connection.Usb);
        }
        if (code != "320F:5088") return null;
        if (!One(1,6,9,2,65) || !One(1,6,16,0) || !One(1,0,33,33) ||
            !One(1,2,8,0) || !One(0xff1c,0x92,64,64)) return null;
        var port = ports.Single(p => p.Is(0xff1c,0x92) && p.Duplex(64) && p.Feature == 0);
        return new(port.Path, "", DeviceKind.Keyboard, null, Connection.Dongle);
    }

    internal static BatteryDevice? G2Receiver(string code, HidPort port) =>
        code is "35BB:A209" or "35BB:A009" && port.Interface(3) && port.Is(0xff02,2) &&
        port.Duplex(64) && port.Feature == 0
            ? new(port.Path, "HECATE G2", DeviceKind.Earbuds, null, Connection.Dongle) : null;

    // Shared IDs appear on unrelated devices. Only classify a complete
    // interface layout on one USB parent. This never selects a vendor query.
    internal static BatteryDevice? SharedInput(string code, string id, HidPort[] ports)
    {
        if (code=="1A2C:8FFF" && ports.Length==8 &&
            ports.Select(p=>p.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()==8 &&
            ports.All(p=>HardwareId(p.Path)==code) && One(0,0xff02,2,65,65) && One(1,1,6,9,2) && One(2,1,2,8) &&
            ports.Count(p=>p.Interface(3) && p.Is(1,6) && p.Input==64 && p.Output==0 && p.Feature==0)==2 &&
            One(3,1,128,2) && One(3,12,1,3) && One(3,0xff01,0xff01,4))
            return new(id,"",DeviceKind.SharedReceiver,null,Connection.Receiver,ShowReceiver:true);
        // These receivers also enumerate a mouse or keyboard emulation device.
        // Only the complete layout identifies the primary input. No vendor I/O.
        // The original G7 is a different receiver from the Pro and V2.
        // Only Windows properties and a declared standard battery field are eligible.
        if (code == "0E6A:0110" && ports.Length == 2 &&
            One(3,0xff02,2,65,65) && One(4,12,1,16,16) &&
            ports.All(p=>p.Product.Trim().Equals("AULA-G7",StringComparison.OrdinalIgnoreCase)))
            return new(id,"AULA G7",DeviceKind.Earbuds,null,Connection.Receiver,ShowReceiver:true);
        if (code=="5253:1021" && ports.Length==5 && One(0,1,2,8) && One(1,1,6,11,2) && One(1,12,1,3) &&
            One(2,0xff0b,0x104,61,61,61) && One(2,0xff01,1,65,65,65) && ports.Any(A7Control) &&
            ports.All(p=>string.IsNullOrWhiteSpace(p.Product) || A7Name(p.Product)))
            return new(id,"MCHOSE A7 Pro",DeviceKind.Mouse,null,Connection.Receiver,ShowReceiver:true);
        if (code == "3837:3033" && ports.Length == 9 && One(0,1,6,9,2) && One(1,1,0,65,65) &&
            One(2,0xff31,0x74,65,65) && One(3,0xff70,0x71,65,65) && One(4,12,1,3) &&
            One(4,1,128,3) && One(4,1,12,2) && One(4,1,6,16,2) && One(5,1,2,8))
        {
            var model=GlwModel(ports);
            return new(id,model,DeviceKind.Keyboard,null,Connection.Receiver,ShowReceiver:true);
        }
        if (code == "25A7:FA70" && ports.Length == 9 && One(0,1,6,9,2) && One(1,1,2,8) &&
            One(1,0xff01,0,8) && One(1,0xff02,2,0,0,8) && One(1,12,1,3) && One(1,1,128,2) &&
            ports.Count(p => p.Interface(1) && p.Is(1,6) && p.Input == 8 && p.Output == 0 && p.Feature == 0) == 3 &&
            !ports.Any(p => p.Product.IndexOf("mouse",StringComparison.OrdinalIgnoreCase) >= 0))
            return new(id,"",DeviceKind.Keyboard,null,Connection.Receiver,ShowReceiver:true);
        if (code == "2B89:0043" && ports.Length == 6 &&
            !ports.Any(p => p.Product.IndexOf("keyboard",StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.Product.IndexOf("K552",StringComparison.OrdinalIgnoreCase) >= 0) &&
            One(0,1,6,9,2) && One(1,1,2,7) &&
            One(1,0xffb5,1,8,8) && One(2,1,6,16) && One(2,1,128,2) && One(2,12,1,3))
            return new(id,"",DeviceKind.Mouse,null,Connection.Receiver,ShowReceiver:true);
        // Validate the control collection independently of the FF60 sibling.
        if (code == "391D:1A37" && One(0,1,2,8) &&
            (One(1,0xff04,1,21,21) || One(1,0xff04,1,64,64)) &&
            One(1,0xff00,1,0,0,1032) && One(1,0xff00,1,0,0,6))
            return new(id,ports.Any(p => p.Product.Equals("Dragonfly F1 V2 Pro+",StringComparison.OrdinalIgnoreCase))
                ? "VGN Dragonfly F1 V2 Pro+" : "",DeviceKind.Mouse,null,Connection.Dongle);
        if (code == "1A2C:7FFF" && One(2,0xff01,1,65,65) && One(1,0xff01,0xff01,4) &&
            One(0,1,6,65,2) && One(1,1,6,64) && One(1,12,1,3) && One(1,1,128,2))
        {
            var models = ports.Select(p=>InputIdentity.WirelessKeyboard(p.Product))
                .Where(name=>name!=null).Distinct().ToArray();
            string name = models.Length == 1 && models[0] is "AULA S98" or "AULA S100" ? models[0]! : "";
            return new(id,name,DeviceKind.Keyboard,null,Connection.Receiver,ShowReceiver:true);
        }
        if (code is not ("1915:1025" or "B6A4:4001")) return null;
        if (ports.Any(p => p.Is(1,6) && InputIdentity.IsF99(p.Product)) &&
            !ports.Any(p => p.Product.IndexOf("mouse",StringComparison.OrdinalIgnoreCase) >= 0))
            return new(id, "AULA F99", DeviceKind.Keyboard, null, Connection.Usb);
        bool One(int mi, int page, int usage, int input, int output = 0, int feature = 0) =>
            ports.Count(p => p.Interface(mi) && p.Is(page,usage) && p.Input == input &&
                p.Output == output && p.Feature == feature) == 1;
        if (code == "1915:1025" && One(2,1,6,9,2) && One(3,1,2,6) &&
            One(3,12,1,3) && One(3,1,128,2))
            return new(id,"",DeviceKind.Keyboard,null,Connection.Dongle);
        if (code == "B6A4:4001" && One(0,1,2,8) && One(1,1,6,9) &&
            One(2,0xff00,1,17) && One(2,0xff01,1,0,0,41))
            return new(id,"",DeviceKind.Mouse,null,Connection.Dongle);
        return null;
    }

    // The same ID is sold with mice alone. Require the keyboard-first layout and
    // a second keyboard report before showing a keyboard receiver, never a level.
    internal static bool HasKeyboardReceiver(HidPort[] ports) =>
        !ports.Any(p => p.Product.IndexOf("mouse", StringComparison.OrdinalIgnoreCase) >= 0) &&
        ports.Any(p => p.Product.Equals("2.4G Wireless Receiver", StringComparison.OrdinalIgnoreCase) ||
            InputIdentity.WirelessKeyboard(p.Product) == "Acer OKR232") &&
        ports.Any(p => p.Interface(0) && p.Is(1,6) && p.Input == 9 && p.Output == 2) &&
        ports.Any(p => p.Interface(1) && p.Is(1,6) && p.Input == 16) &&
        ports.Any(p => p.Interface(2) && p.Is(1,2) && p.Input == 7);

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
        Add(BatteryProtocol.BitMouse, "373B:124F 373B:1155 373B:1154+", "ATK Zero");
        Add(BatteryProtocol.BitMouse, "373B:124C+", "VXE R1 NK");
        Add(BatteryProtocol.BitMouse, "373B:1216 373B:12CD");
        Add(BatteryProtocol.LeobogGm3, "258A:0138", "LEOBOG GM3");
        Add(BatteryProtocol.RogOmni, "0B05:1ACE", "ROG OMNI");
        Add(BatteryProtocol.EposH3, "1395:0303 1395:0101+", "EPOS H3PRO Hybrid", DeviceKind.Earbuds);
        Add(BatteryProtocol.Yjx, "A8A5:2255");
        Add(BatteryProtocol.XcMouse, "249A:5C2F");
        Add(BatteryProtocol.XcFeature, "248D:5B5F");
        Add(BatteryProtocol.Fa65, "1D57:FA65");
        Add(BatteryProtocol.Razer, "1532:00B7", "Razer DeathAdder V3 Pro");
        Add(BatteryProtocol.Razer, "1532:00BF", "Razer DeathAdder V4 Pro");
        Add(BatteryProtocol.Razer, "1532:00A6", "Razer Viper V2 Pro");
        Add(BatteryProtocol.Razer, "1532:00B8", "Razer Viper V3 HyperSpeed");
        Add(BatteryProtocol.Razer, "1532:00C1", "Razer Viper V3 Pro");
        Add(BatteryProtocol.Razer, "1532:00DF", "Razer Viper V3 Pro SE");
        Add(BatteryProtocol.Razer, "1532:00AB", "Razer Basilisk V3 Pro");
        Add(BatteryProtocol.Razer, "1532:00B9", "Razer Basilisk V3 X HyperSpeed");
        Add(BatteryProtocol.Razer, "1532:00E6 1532:00E5+", "Razer Viper V4 Pro");
        Add(BatteryProtocol.Razer, "1532:00E3 1532:00E2+", "Razer Basilisk V4 Pro");
        Add(BatteryProtocol.HidPlus, "046D:C52B 046D:C532 046D:C548 046D:C539 046D:C53A 046D:C53F 046D:C541 046D:C547 046D:C54D 046D:C54F 046D:C52F 046D:C534 046D:C545 046D:C53D");
        Add(BatteryProtocol.HidPlus, "046D:C094+ 046D:C09B+");
        AddWireless(Add);
        Add(BatteryProtocol.Compx, "3554:F508 3554:F507+ 3710:5406 3710:3414+ 3554:F58C+ 35BB:D017");
        Add(BatteryProtocol.Compx, "3554:F55D", "Redragon M916 Pro");
        Add(BatteryProtocol.Compx, "3554:FB35 3554:FB36+");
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
        Add(BatteryProtocol.Rapoo, "24AE:1462", "Rapoo VT3 V2");
        Add(BatteryProtocol.Rapoo, "24AE:1464", "Rapoo VT3S V2");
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
        Add(BatteryProtocol.G3, "3837:4245 3837:418C+", "MCHOSE G3 V2");
        Add(BatteryProtocol.V9, "3837:600A", "MCHOSE V9 Turbo+", DeviceKind.Earbuds);
        Add(BatteryProtocol.V9, "3837:6009 3837:600D 291D:385D", "", DeviceKind.Earbuds);
        Add(BatteryProtocol.A7, "38A6:0001", "AULA A7 Pro", DeviceKind.Earbuds);

        const DeviceKind kb = DeviceKind.Keyboard;
        Add(BatteryProtocol.Mk71, "2717:50A8 2717:50A9", "Xiaomi MK71 Pro", kb);
        Add(BatteryProtocol.AulaWired, "258A:010C+", "", kb);
        Add(BatteryProtocol.MchoseG87, "41E4:2201+", "MCHOSE G87", kb);
        Add(BatteryProtocol.MonsGeek, "3151:4011", "MonsGeek", kb);
        Add(BatteryProtocol.ByKeyboard, "3554:FA09 41E4:2001 3554:FA08 3554:FB40", "", kb);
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
        if (code == "1EA7:0066" && ports.Any(p => InputIdentity.NamedKind(p.Product)==DeviceKind.Keyboard))
            return null;
        if (FixedHeadset(code, ports) != null) return null;
        if (profile.Protocol == BatteryProtocol.RogOmni) return OmniTarget.Match(code, profile, ports);
        // Some FA09 keyboards push a checksummed status on power changes
        // and never answer 4A. "2.4" is not enough to assert a model.
        if (code == "3554:FA09" && ports.Any(p => p.Is(0xff02,2) && p.B98Receiver && p.Product == "2.4"))
        {
            var notifications = ports.Where(p => p.Is(0xff02,2)).ToArray();
            return notifications.Length == 1 && notifications[0].Interface(1) &&
                notifications[0].Duplex(20) && notifications[0].Feature == 0
                ? new(code,new(BatteryProtocol.ByPush,"iLovbee B98",DeviceKind.Keyboard),notifications[0]) : null;
        }
        if (profile.Protocol == BatteryProtocol.InphicSle)
        {
            var channels = ports.Where(p => p.Is(0xffb2,1)).ToArray();
            if (channels.Length != 1 || !channels[0].Interface(1) || !channels[0].Duplex(64) ||
                channels[0].Feature != 0 || !ports.Any(p => p.Is(1,2) && p.Input == 7) ||
                !ports.Any(p => p.Is(0xffb1,1) && p.Input == 0 && p.Output == 13) ||
                !ports.Any(p => p.Is(0xffb3,1) && p.Duplex(10))) return null;
            // Keep the brand label separate from the packet and layout checks.
            var brand = channels[0].Product.Equals("Inphic IN9 SLE",StringComparison.OrdinalIgnoreCase) ? "Inphic" : "";
            return new(code,profile with {Model=brand},channels[0]);
        }
        if (profile.Protocol == BatteryProtocol.BetopKp70C)
        {
            var controls = ports.Where(p => p.Is(0xff,3) || p.Is(0xff00,3)).ToArray();
            if (controls.Length != 1 || !controls[0].Is(0xff,3) || !controls[0].Interface(1) ||
                !controls[0].Duplex(64) || controls[0].Feature != 0 ||
                !controls[0].Product.Equals("BTP-KP70C XINPUT DONGLE",StringComparison.OrdinalIgnoreCase) ||
                !ports.Any(p => p.Interface(1) && p.Is(1,6) && p.Input == 27 && p.Output == 2) ||
                !ports.Any(p => p.Interface(1) && p.Is(1,2) && p.Input == 6)) return null;
            return new(code,profile,controls[0]);
        }
        // FEFE receivers can have another FF60 collection on MI_04. It
        // never carries the AJAZZ command stream, even if both are 65 B.
        if (code == "0C45:FEFE")
        {
            var controls = ports.Where(p => p.Is(0xff60,0x61) && p.Interface(3)).ToArray();
            if (controls.Length != 1 || controls[0].Feature != 0) return null;
            var command = controls[0];
            if (ports.Any(p => p.Product.Equals("Langtu T87-2.4G",StringComparison.OrdinalIgnoreCase)) &&
                (!command.Duplex(33) || !command.Product.Equals("Langtu T87-2.4G",StringComparison.OrdinalIgnoreCase) ||
                 ports.Any(p => p.Product.Length != 0 && !p.Product.Equals(command.Product,StringComparison.OrdinalIgnoreCase))))
                return null;
            if (command.SonixRadio)
            {
                if (ports.Count(p=>p.Is(0xff60,0x61))!=1 || ports.Any(p=>p.Is(0xff59,0x61) &&
                    p.Product.Length!=0 && p.Product!=command.Product)) return null;
                return new(code,new(BatteryProtocol.SonixRadio,"",DeviceKind.Keyboard),command);
            }
            if (command.Product.Equals("AJAZZ AK980 PRO 2.4G", StringComparison.OrdinalIgnoreCase))
            {
                if (!(command.Duplex(33) || command.Duplex(65)) || ports.Any(p => p.Is(0xff60,0x61) &&
                    !p.Product.Equals(command.Product,StringComparison.OrdinalIgnoreCase))) return null;
                return new(code,new(BatteryProtocol.HfdKeyboard,"AJAZZ AK980 PRO",DeviceKind.Keyboard),command);
            }
            if (command.Product.Equals("AJAZZ AK820MAX", StringComparison.OrdinalIgnoreCase) && command.Duplex(33))
            {
                var peers = ports.Where(p => p.Is(0xff59,0x61)).ToArray();
                if (peers.Length != 1 || !peers[0].Interface(4) || !peers[0].Duplex(65) || peers[0].Feature != 0 ||
                    !peers[0].Product.Equals(command.Product,StringComparison.OrdinalIgnoreCase)) return null;
                return new(code,new(BatteryProtocol.HfdKeyboard,"AJAZZ AK820MAX",DeviceKind.Keyboard),command);
            }
        }
        // When the product string is unavailable, require both companion
        // collections on the same physical keyboard. Leave the model unnamed.
        bool unnamedKeyboard = code == "320F:5088" &&
            ports.Count(p => p.Is(1,6) && p.Input == 9 && p.Output == 2 && p.Feature == 65) == 1 &&
            ports.Count(p => p.Is(0xffef,0) && p.Duplex(64) && p.Feature == 0) == 1;
        bool Accept(HidPort p) => profile.Protocol switch
        {
            BatteryProtocol.Lingbao => p.Is(0xff00,1) && p.Interface(1) && p.Duplex(0) && p.Feature == 33 &&
                p.Product == "Wireless-Receiver" && ports.Count(x => x.Is(0xff00,1)) == 1 &&
                ports.Any(x => x.Is(0x8c,6) && x.Duplex(65) && x.Feature == 0),
            BatteryProtocol.Mk71 => p.Is(0xff1c,0x92) && p.Duplex(64),
            BatteryProtocol.AulaWired => p.Is(0xff00,1) && p.Feature == 520,
            BatteryProtocol.EposH3 => p.Interface(3) && p.Is(0xffff,1) && p.Duplex(107) && p.Feature == 0,
            BatteryProtocol.Yjx => p.Interface(2) && p.Is(0xff01,0x10) && p.Feature == 0 &&
                (p.Duplex(64) && p.Product.ToUpperInvariant() is "EWEADN E7 PRO" or "EWEADN E7" or "AJ139 V2 MC" ||
                 p.Duplex(65) && p.Product.ToUpperInvariant() is "USB RECEIVER" or "MCHOSE G7"),
            BatteryProtocol.XcMouse => p.Interface(2) && (p.Is(1,0) || p.Is(0xff01,0x10)) &&
                p.Duplex(33) && p.Feature == 0,
            BatteryProtocol.XcFeature => p.Interface(1) && p.Is(0xff00,1) && p.Duplex(0) && p.Feature == 33,
            BatteryProtocol.Fa65 => p.Interface(2) && p.Is(10,0) && p.Input == 5 && p.Output == 0 && p.Feature == 0,
            BatteryProtocol.LeobogGm3 => p.Interface(1) && p.Is(0xff02, 2) && p.Input == 8 &&
                p.Output == 0 && p.Feature == 520 && p.Product.Trim().Equals("Gaming MS", StringComparison.OrdinalIgnoreCase),
            BatteryProtocol.MchoseG87 => p.Interface(1) && p.Is(0xff00, 1) && p.Input == 8 &&
                p.Output == 0 && p.Feature == 520 && p.Product.Trim().Equals("MCHOSE G87", StringComparison.OrdinalIgnoreCase),
            BatteryProtocol.Evision when unnamedKeyboard && p.Product.Length == 0 =>
                p.Is(0xff1c,0x92) && p.Duplex(64) && p.Feature == 0,
            BatteryProtocol.Razer when code is "1532:00E5" or "1532:00E6" or "1532:00E2" or "1532:00E3" =>
                p.Interface(3) && p.Is(12, 1) && p.Feature == 91 && p.Output == 0,
            BatteryProtocol.Razer => p.Interface(0) && p.Is(1, 2) &&
                p.Input == 9 && p.Output == 0 && p.Feature == 91,
            BatteryProtocol.HidPlus => p.Duplex(20) && (p.Is(0xff00, 2) || p.Is(0xff43, 0x602) ||
                p.Is(0xff43, 0x202) || code == "046D:C54F" && p.Is(0xff43, 0x302)),
            BatteryProtocol.MHub => p.Duplex(64) && p.Is(profile.Kind == DeviceKind.Keyboard ? 0xff80 : 0xff01, 1),
            BatteryProtocol.G3 => p.Is(0xff01, 0x10) && p.Duplex(65) &&
                p.Product.IndexOf("G3", StringComparison.OrdinalIgnoreCase) >= 0,
            BatteryProtocol.BitMouse => p.Is(0xff05, 1) && p.Output == 64 && p.Input is >= 8 and <= 65,
            BatteryProtocol.Compx when code is "3554:FB35" or "3554:FB36" =>
                p.Is(0xff02,2) && p.Duplex(17) && p.Feature == 0 &&
                ports.Count(x => x.Is(0xff04,2) && x.Duplex(0) && x.Feature == 8) == 1 &&
                ports.Any(x => x.Is(0xff05,0) && x.Input == 8 && x.Output == 0 && x.Feature == 0) &&
                ports.Any(x => x.Is(0xff03,0) && x.Input == 8 && x.Output == 0 && x.Feature == 0),
            BatteryProtocol.Compx => p.Is(0xff02, 2) && p.Duplex(17),
            BatteryProtocol.Areson or BatteryProtocol.AresonSteps => p.Is(0xff02, 2) && p.Feature == 17,
            BatteryProtocol.Rapoo when code == "24AE:1462" =>
                p.Interface(1) && p.Is(0xff00,2) && p.Duplex(19) && p.Feature == 0 &&
                ports.Count(x=>x.Is(0xff00,2)) == 1 && ports.Any(x=>x.Interface(0) && x.Is(1,2) && x.Input==8),
            BatteryProtocol.Rapoo when code == "24AE:1464" => p.Is(0xff00, 2) && p.Duplex(19) && p.Feature == 0,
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
            BatteryProtocol.ByKeyboard when code is "3554:FA08" or "3554:FB40" =>
                (p.Is(0xff04, 2) || p.Is(0xff02, 2)) && p.Duplex(20),
            BatteryProtocol.ByKeyboard when code == "3554:FA09" && InputIdentity.IsF99(p.Product) =>
                p.Is(0xff02,2) && p.Duplex(20) && p.Feature == 0,
            BatteryProtocol.ByKeyboard => (p.Is(0xff04, 2) || p.Is(0xff02, 2)) &&
                p.Duplex(20) && ports.Any(x => x.Is(0xff04, 2)),
            BatteryProtocol.Vgn => p.Is(0xff02, 2) && p.Duplex(20),
            BatteryProtocol.Haste => p.Is(0xff00, 1) && p.Interface(2) && p.Duplex(65),
            BatteryProtocol.Haste2 => p.Is(0xff00, 1) && p.Duplex(64),
            BatteryProtocol.V9 => p.Is(0xff90,1) && p.Duplex(64),
            BatteryProtocol.A7 => p.Is(0xff90,1) && p.Input is >= 4 and <= 65 && p.Output is >= 3 and <= 65,
            BatteryProtocol.NearLink => p.Is(0xffa0, 2) && p.Duplex(64),
            BatteryProtocol.L7Mix => p.Is(0x8c, 1) && p.Duplex(33) && p.Feature == 1001 &&
                p.Interface(profile.Cable ? 2 : 1) && p.Product.Equals("L7 Mix", StringComparison.OrdinalIgnoreCase),
            BatteryProtocol.Eweadn => p.Is(0xff00, 1) && p.Feature == 64,
            BatteryProtocol.K7 => p.Is(0xff01, 1) && p.Feature is 21 or 64 or 65,
            _ => AcceptWireless(code, profile.Protocol, p)
        };

        var matches = ports.Where(Accept).ToArray();
        if (code == "05AC:024F" && matches.Length == 0 && !ports.Any(p => p.Page == 0xff60) &&
            ports.Count(p => p.Interface(1) && p.Is(0xff04,2) && p.Duplex(0) && p.Feature > 0) == 1)
        {
            matches = ports.Where(p => p.Interface(1) && p.Is(0xff02,2) && p.Duplex(20)).ToArray();
            profile = new(BatteryProtocol.ByKeyboard, "", DeviceKind.Keyboard);
        }
        if (matches.Length != 1) return null;
        var port = matches[0];
        if (profile.Protocol == BatteryProtocol.Lingbao)
        {
            // Only the complete receiver layout on one physical USB parent can
            // identify an empty cache immediately after re-enumeration.
            bool exact = ports.Length == 6 &&
                ports.Any(p => p.Is(1,2) && p.Input == 8 && p.Output == 0 && p.Feature == 0) &&
                ports.Any(p => p.Is(1,6) && p.Input == 8 && p.Output == 0 && p.Feature == 0) &&
                ports.Any(p => p.Is(12,1) && p.Input == 3 && p.Output == 0 && p.Feature == 0) &&
                ports.Any(p => p.Is(1,0) && p.Input == 16 && p.Output == 0 && p.Feature == 0);
            return new(code, profile, port, LingbaoLayout: exact);
        }
        if (code == "0C45:FEFE" && port.Feature == 0)
        {
            string? model = port.Product.Trim().ToUpperInvariant() switch
            {
                "AULA F87PROV2D DONGLE" => "AULA F87ProV2",
                "MINI 60 HE PRO DONGLE" => "AULA MINI 60 HE PRO",
                "2.4G DONGLE" => "",
                _ => null
            };
            if (model != null) profile = new(BatteryProtocol.HfdKeyboard,model,DeviceKind.Keyboard);
            // These keyboards also use the nine-collection FEFE layout. The
            // name alone does not justify switching to another vendor command.
            else if (ports.Length == 9 && ports.Count(p => p.Interface(4) && p.Is(0xff59,0x61) &&
                p.Duplex(65) && p.Feature == 0 && p.Product.Equals(port.Product,StringComparison.OrdinalIgnoreCase)) == 1)
            {
                bool One(int mi,int page,int usage,int input,int output=0) =>
                    ports.Count(p => p.Interface(mi) && p.Is(page,usage) && p.Input == input &&
                        p.Output == output && p.Feature == 0) == 1;
                bool layout = One(0,1,6,9,2) && One(1,1,2,6) && One(2,1,6,16) &&
                    One(2,1,14,9) && One(2,1,128,2) && One(2,12,1,3) && One(2,0xffff,1,4);
                profile = profile with { Model = port.Product.ToUpperInvariant() switch
                {
                    "YUNZII B98 PRO 2.4G" when layout => "YUNZII B98 PRO",
                    "ERA75 2.4G WIRELESS" when layout => "ERA75",
                    "LANGTU T87-2.4G" when layout => "Langtu T87",
                    "GS3101T-PRO 2.4G" when layout => "GS3101T-PRO",
                    "MINI 68 HE PRO DONGLE" => "MINI 68 HE PRO",
                    "SMART875" => "SMART875",
                    _ => profile.Model
                }};
                if (profile.Model is "GS3101T-PRO" or "Langtu T87" && port.Duplex(33))
                    profile = profile with { Protocol = BatteryProtocol.HfdKeyboard };
            }
            if (port.Product.Equals("Langtu T87-2.4G",StringComparison.OrdinalIgnoreCase) &&
                profile.Model != "Langtu T87") return null;
        }
        if (code == "3554:FA09" && ports.Any(p => InputIdentity.IsF99(p.Product)))
            profile = profile with { Model = "AULA F99" };
        if (profile.Protocol == BatteryProtocol.Nano8K) return new(code, profile, port, port);
        if (profile.Protocol == BatteryProtocol.Evision)
            profile = profile with { Model = EvisionName(port.Product) };
        if (profile.Protocol == BatteryProtocol.HidPlus && IsLegacyReceiver(code))
        {
            var other = ports.Where(p => p.Is(0xff00, 1) && p.Duplex(7)).ToArray();
            return new(code, profile, port, ShortPort: other.Length == 1 ? other[0] : null);
        }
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
