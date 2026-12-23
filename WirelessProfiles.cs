namespace DenoBattery;

static partial class UsbProfiles
{
    public static bool IsLegacyReceiver(string id) => id is "046D:C52B" or "046D:C532" or "046D:C534" or "046D:C52F";
    internal static bool IsSlowAudio(string? code) => code != null && Profiles.TryGetValue(code, out var profile) &&
        profile.Protocol is BatteryProtocol.BlackShark or BatteryProtocol.BlackSharkX or BatteryProtocol.SharkPa;

    static void AddWireless(Action<BatteryProtocol, string, string, DeviceKind> register)
    {
        void Mouse(BatteryProtocol p, string codes, string name) => register(p, codes, name, DeviceKind.Mouse);
        void Audio(BatteryProtocol p, string codes, string name) => register(p, codes, name, DeviceKind.Earbuds);

        Audio(BatteryProtocol.Centurion, "046D:0AF7", "Logitech PRO X 2 LIGHTSPEED");
        Audio(BatteryProtocol.Centurion, "046D:0AD8", "Logitech G735");
        Audio(BatteryProtocol.Centurion, "046D:0B18", "Logitech G522 LIGHTSPEED");
        Audio(BatteryProtocol.Centurion, "046D:0B21", "Logitech G325 LIGHTSPEED");
        Audio(BatteryProtocol.Centurion, "046D:0B35", "Logitech ASTRO A20 X");
        Audio(BatteryProtocol.Avnera, "1532:0528", "Razer BlackShark V2 Pro (2020)");
        Audio(BatteryProtocol.Avnera, "1532:0536", "Razer Barracuda X (2021)");
        Audio(BatteryProtocol.Avnera, "1532:051C", "Razer Nari");
        Audio(BatteryProtocol.SharkPa, "1532:0555", "Razer BlackShark V2 Pro (2023)");
        Audio(BatteryProtocol.SharkPa, "1532:0A49", "Razer BlackShark V2 Pro (Xbox)");
        Audio(BatteryProtocol.BlackShark, "1532:0577 1532:0A55 1532:101B", "Razer BlackShark V3 Pro");
        Audio(BatteryProtocol.BlackShark, "1532:057A", "Razer BlackShark V3");
        Audio(BatteryProtocol.BlackShark, "1532:0565", "Razer BlackShark V2 HyperSpeed");
        Audio(BatteryProtocol.BlackShark, "1532:0574", "Razer Barracuda X Chroma");
        Audio(BatteryProtocol.BlackSharkX, "1532:057D", "Razer BlackShark V3 X");

        Mouse(BatteryProtocol.WlMouse, "36A7:A856", "WLMouse Beast X V2");
        Mouse(BatteryProtocol.WlMouse, "36A7:A860", "WLMouse Beast G");
        Mouse(BatteryProtocol.WlMouse, "36A7:A868", "WLMouse Beast X Mini Pro");
        Mouse(BatteryProtocol.WlMouse, "36A7:A870", "WLMouse Beast X Pro");
        Mouse(BatteryProtocol.WlMouse, "36A7:A878", "WLMouse Sword X 8K");
        Mouse(BatteryProtocol.WlMouse, "36A7:A880", "WLMouse Beast MAX");
        Mouse(BatteryProtocol.WlMouse, "36A7:A882", "WLMouse");
        Mouse(BatteryProtocol.WlMouse, "36A7:A883", "WLMouse Beast X 8K");
        Mouse(BatteryProtocol.WlMouse, "36A7:A885", "WLMouse Beast X Mini");
        Mouse(BatteryProtocol.WlMouse, "36A7:A874", "WLMouse YING");
        Mouse(BatteryProtocol.WlMouse, "258A:2022 258A:2011+", "Glorious Model O Wireless");
        Mouse(BatteryProtocol.WlMouse, "258A:2023 258A:2012+", "Glorious Model D Wireless");
        Mouse(BatteryProtocol.WlMouse, "258A:2024 258A:2013+", "Glorious Model O- Wireless");
        Mouse(BatteryProtocol.WlMouse, "258A:2025 258A:2014+", "Glorious Model D- Wireless");
        Mouse(BatteryProtocol.WlMouse, "258A:2033", "Glorious Model O 2 Wireless");
        Mouse(BatteryProtocol.WlMouse, "258A:2034 258A:2036 258A:201A+", "Glorious Model D 2 PRO");
        Mouse(BatteryProtocol.Finalmouse, "361D:0100", "Finalmouse UltralightX");
        Mouse(BatteryProtocol.Finalmouse, "361D:0300 361D:0301", "Finalmouse Starlight X");

        Mouse(BatteryProtocol.Bragi, "1B1C:2B00 1B1C:1BDC 1B1C:1BA6", "Corsair");
        Audio(BatteryProtocol.CorsairVoid, "1B1C:1B1C 1B1C:1B27 1B1C:0A14 1B1C:0A16 1B1C:0A17 1B1C:0A1D " +
            "1B1C:0A1A 1B1C:1B2A 1B1C:1B23 1B1C:1B29 1B1C:0A55 1B1C:0A51 1B1C:0A52 1B1C:0A38 " +
            "1B1C:0A4F 1B1C:0A2B 1B1C:0A75 1B1C:0A56", "");

        Mouse(BatteryProtocol.Aerox, "1038:1838 1038:1878", "SteelSeries Aerox 3 Wireless");
        Mouse(BatteryProtocol.Aerox, "1038:1890", "SteelSeries Aerox 3 Wireless Gen 2");
        Mouse(BatteryProtocol.Aerox, "1038:1852 1038:185C 1038:1860", "SteelSeries Aerox 5 Wireless");
        Mouse(BatteryProtocol.Aerox, "1038:1858", "SteelSeries Aerox 9 Wireless");
        Mouse(BatteryProtocol.Aerox, "1038:1840", "SteelSeries Prime Wireless");
        Mouse(BatteryProtocol.Aerox, "1038:1848", "SteelSeries Prime Mini Wireless");
        Mouse(BatteryProtocol.Rival, "1038:1726", "SteelSeries Rival 650 Wireless");
        Mouse(BatteryProtocol.Rival, "1038:1830 1038:1872", "SteelSeries Rival 3 Wireless");
        Audio(BatteryProtocol.Arctis, "1038:12B3 1038:12B6 1038:12D7", "SteelSeries Arctis");
        Audio(BatteryProtocol.Arctis, "1038:1260 1038:12AD 1038:1252", "SteelSeries Arctis");
        Audio(BatteryProtocol.NovaPro, "1038:12E0 1038:12E5 1038:225D", "SteelSeries Arctis Nova Pro Wireless");
        Audio(BatteryProtocol.Nova, "1038:220E 1038:2212 1038:2216 1038:2236", "SteelSeries Arctis 7+");
        Audio(BatteryProtocol.Nova, "1038:2269 1038:226D", "SteelSeries Arctis Nova 3P");
        Audio(BatteryProtocol.Nova, "1038:2232 1038:2253", "SteelSeries Arctis Nova 5");
        Audio(BatteryProtocol.Nova, "1038:2202 1038:22A1 1038:227E 1038:2206 1038:2258 1038:229E " +
            "1038:22AD 1038:223A 1038:22A9 1038:227A 1038:22A4 1038:22A5 1038:220A 1038:22A7", "SteelSeries Arctis Nova 7");

        Mouse(BatteryProtocol.Haste, "0951:16E1", "HyperX Pulsefire Dart");
        Mouse(BatteryProtocol.Haste2, "03F0:0DA0", "HyperX Pulsefire Haste 2 Mini");
        Mouse(BatteryProtocol.Haste2, "03F0:06BF", "HyperX Pulsefire Saga Pro");
        Audio(BatteryProtocol.Cloud3, "03F0:0FCC 03F0:05B7 03F0:0C9D", "HyperX Cloud III Wireless");
        Audio(BatteryProtocol.Cloud3, "03F0:069F 03F0:0995 03F0:0795", "HyperX Cloud II Core Wireless");
        Audio(BatteryProtocol.Cloud3S, "03F0:06BE 03F0:02CC", "HyperX Cloud III S Wireless");
        Audio(BatteryProtocol.Cloud3S, "03F0:03C6", "HyperX Cloud Stinger 3");
        Audio(BatteryProtocol.Cloud2, "03F0:0696 03F0:018B", "HyperX Cloud II Wireless");
        Audio(BatteryProtocol.CloudAlpha, "03F0:098D", "HyperX Cloud Alpha Wireless");
        Audio(BatteryProtocol.Stinger, "03F0:0A93 03F0:0A8E 03F0:0B93 0951:170B 0951:1713", "HyperX Cloud Stinger Core");
        Audio(BatteryProtocol.Stinger, "0951:173F", "HyperX Cloud Core Wireless DTS");
        Audio(BatteryProtocol.Moondrop, "35D8:0133", "MOONDROP GM01 Pro");
        Audio(BatteryProtocol.McAudio, "3837:6011", "MCHOSE V9 Pro 2");
        Audio(BatteryProtocol.Jabra, "0B0E:2E51", "Jabra Link 390");
        Audio(BatteryProtocol.Jabra, "0B0E:2548+", "Jabra Evolve3 75");
        Mouse(BatteryProtocol.Rawm, "1915:232A 1915:232B 1915:2335 1915:2336 1915:233B 1915:233C " +
            "1915:2346 1915:2347 1915:234B", "RAWM");
        Mouse(BatteryProtocol.Rawm, "1915:234A+", "RAWM Leviathan V4");
        Mouse(BatteryProtocol.Nano8K, "373B:1178", "ATK 8K Nano");
        Mouse(BatteryProtocol.Msi, "0DB0:9E22", "MSI VERSA 300 ELITE WIRELESS");
        Mouse(BatteryProtocol.Msi, "0DB0:0D3C 0DB0:0D3B+", "MSI Clutch GM31 Lightweight Wireless");
        Mouse(BatteryProtocol.Hs6209, "1EA7:0066 1EA7:0064 32C2:0018 32C2:0064 32C2:0066", "");
        Mouse(BatteryProtocol.Hs6219, "32C2:0027", "");
        Mouse(BatteryProtocol.InphicSle, "7768:642C", "");
        register(BatteryProtocol.BetopKp70C, "20BC:5174", "BETOP KP70C", DeviceKind.Gamepad);
        Mouse(BatteryProtocol.Lingbao, "088D:052F", "");
        Mouse(BatteryProtocol.Sprime, "1915:AC1C 1915:AD8C 1915:AC11+ 1915:AC12+ 1915:AC13+", "Sprime PM1");
        Mouse(BatteryProtocol.Sprime, "1915:AE1C 1915:AE11+", "Ninjutso Sora V2");
        Mouse(BatteryProtocol.Ninjutso, "093A:EB01 093A:E020+", "Ninjutso Ten / Air");
        Mouse(BatteryProtocol.Delux, "248A:5B2F 248A:5B2E+", "");
        Mouse(BatteryProtocol.Dareu, "260D:1131 260D:1148+", "DAREU A980 Pro");
        Mouse(BatteryProtocol.Eweadn, "372E:1019", "RK M3");
        Mouse(BatteryProtocol.Eweadn, "372E:101F", "Machenike L9 X1");
        Mouse(BatteryProtocol.Sc580, "089D:062F 088D:062E+", "AULA SC580");
        register(BatteryProtocol.Dareu, "260D:0042 260D:0046+", "DAREU EK75 Pro", DeviceKind.Keyboard);
        register(BatteryProtocol.Hero68, "372E:106C", "AULA HERO 68 Air", DeviceKind.Keyboard);
        register(BatteryProtocol.Evision, "320F:5088 320F:5055+ 373B:1012 373B:305F", "", DeviceKind.Keyboard);
    }

    static string EvisionName(string product)
    {
        foreach (var suffix in new[] { " 2.4G Dongle", " Dongle" })
            if (product.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return product.Substring(0, product.Length - suffix.Length);
        return product;
    }

    static bool AcceptWireless(string code, BatteryProtocol protocol, HidPort p)
    {
        // No output to keyboard/mouse collections. Limit all variable length vendor reports.
        bool vendor = p.Page >= 0xff00;
        bool io = p.Input is >= 4 and <= 256 && p.Output is >= 4 and <= 256;
        return protocol switch
        {
            BatteryProtocol.Centurion when code == "046D:0AD8" => p.Is(0xff03,1) && p.Duplex(271),
            BatteryProtocol.Centurion => p.Is(0xffa0,1) && p.Duplex(64),
            BatteryProtocol.Avnera => p.Is(0xff00, 1) && p.Feature == 64 && p.Interface(code == "1532:051C" ? 5 : 3),
            BatteryProtocol.SharkPa => p.Is(0xff00, 1) && p.Duplex(64) && p.Interface(3),
            BatteryProtocol.BlackShark when code is "1532:0565" or "1532:0574" =>
                p.Is(0xff14, 1) && p.Duplex(64) && p.Interface(3),
            BatteryProtocol.BlackShark => vendor && p.Interface(5) && p.Duplex(64),
            BatteryProtocol.BlackSharkX => p.Interface(0) && p.Feature == 64,
            BatteryProtocol.WlMouse => p.Feature == 65 && (code.StartsWith("258A:") ? vendor : p.Is(0xffff, 0)),
            BatteryProtocol.Finalmouse => p.Page == 0xff00 && (p.Usage == 1 || code != "361D:0100") && io && p.Input >= 7,
            BatteryProtocol.Bragi => vendor && p.Input is 64 or 65 && p.Output is 64 or 65,
            BatteryProtocol.CorsairVoid => p.Page is 0xffc5 or 0xff00 && io && p.Input >= 5,
            BatteryProtocol.Aerox => vendor && io && p.Interface(3),
            BatteryProtocol.Rival => vendor && io && p.Interface(code == "1038:1726" ? 0 : 3),
            BatteryProtocol.Arctis => p.Is(0xff43, 0x202) && io,
            BatteryProtocol.NovaPro => vendor && p.Interface(4) && io && p.Input >= 16,
            BatteryProtocol.Nova => p.Is(0xffc0, 1) && io && p.Input >= 7,
            BatteryProtocol.Cloud3 => (vendor || p.Page == 0x01c0) && (p.Duplex(62) || p.Duplex(64) &&
                code is "03F0:069F" or "03F0:0995" or "03F0:0795"),
            BatteryProtocol.Cloud3S => (vendor || p.Page == 0x01c0) && p.Duplex(64),
            BatteryProtocol.Cloud2 => p.Is(0xff90, 0x303) && io && p.Input >= 8,
            BatteryProtocol.CloudAlpha => vendor && io,
            BatteryProtocol.Stinger => p.Is(0xff00, 1) && p.Feature is 32 or 64,
            BatteryProtocol.Nano8K => p.Is(0xff10,1) && p.Feature is >= 9 and <= 65 && p.Input is >= 11 and <= 65,
            BatteryProtocol.Msi => p.Interface(1) && p.Duplex(65) &&
                (code == "0DB0:9E22" ? p.Is(0xff0d,0xb0) : p.Is(0xff00,1)),
            BatteryProtocol.Hs6209 => p.Is(0xffb5,1) && p.Duplex(8) && p.Feature == 0,
            BatteryProtocol.Hs6219 => p.Interface(2) && p.Is(0xff0f,1) && p.Input == 32 && p.Output == 16 && p.Feature == 0,
            BatteryProtocol.Sprime => p.Is(0xffa0,1) && p.Feature == 32,
            BatteryProtocol.Ninjutso => p.Is(0xff01,1) && p.Feature == 16,
            BatteryProtocol.Delux => p.Is(0xff00,1) && p.Feature == 33,
            BatteryProtocol.Dareu => p.Is(12,1) && p.Feature == 65,
            BatteryProtocol.Moondrop => p.Is(12,1) && (p.Interface(3) || p.Interface(4)) && p.Duplex(64),
            BatteryProtocol.McAudio => p.Is(0xff07,0x222) && p.Duplex(64),
            BatteryProtocol.Jabra => p.Is(0xff00,5) && p.Duplex(64),
            BatteryProtocol.Rawm => p.Is(0xff00,1) && p.Duplex(65),
            BatteryProtocol.Sc580 => p.Is(0xff02,0) && p.Duplex(33),
            BatteryProtocol.Hero68 => p.Is(0xff60,0x61) && p.Duplex(20),
            BatteryProtocol.Evision => p.Is(0xff1c,0x92) && code switch
            {
                "373B:1012" => p.Duplex(64) && p.Product == "ATK Z87 Dongle",
                "373B:305F" => p.Duplex(64) && p.Product == "ATK V100 2.4G Dongle",
                "320F:5088" when p.Duplex(64) && p.Feature == 0 &&
                    EvisionName(p.Product).ToUpperInvariant() is "ATK V75K" or "V75K" => true,
                _ => (p.Duplex(32) || code == "320F:5088" && p.Duplex(64) && p.Feature == 0)
                    && EvisionName(p.Product).ToUpperInvariant() is "ATK V75X" or "VGN S99"
                    or "VGN V98PRO V2" or "VGN V98 PRO" or "VGN V98PRO" or "VGN N75 PRO" or "VGN VXE75 V2"
                    or "VGN VXE75" or "VXE V87" or "VXE V87 RGB" or "WIRELESS GAMING KEYBOARD" or "RAINY 75"
            },
            _ => false
        };
    }
}
