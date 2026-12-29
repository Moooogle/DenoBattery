namespace DenoBattery;

static class InputIdentity
{
    public static bool IsAtk(string id) =>
        id.IndexOf("vid_373b&pid_124f", StringComparison.OrdinalIgnoreCase) >= 0 ||
        id.IndexOf("vid_373b&pid_1155", StringComparison.OrdinalIgnoreCase) >= 0;

    public static int? AtkPercent(ReadOnlySpan<byte> reply) =>
        reply.Length >= 8 && reply[0] == 8 && reply[1] == 0x72 && reply[2] == 0 && reply[5] == 0x07 &&
        reply[6] >= 1 && reply[6] <= reply.Length - 7 && reply[7] <= 100 ? reply[7] : null;

    public static string Model(string? reported)
    {
        var name = reported?.Trim() ?? "";
        return name.ToLowerInvariant() switch
        {
            "hid keyboard device" or "hid-compliant mouse" or "hid keyboard" or "usb keyboard" or
            "wireless keyboard" or "wired keyboard" or "wired usb keyboard" or "wireless mouse" or
            "usb gaming keyboard" or "gaming keyboard" or "mechanical keyboard" or "usb mechanical keyboard" or
            "wired mechanical keyboard" or "usb wired keyboard" or "机械键盘" or "有线键盘" or "keyboard" or
            "usb mouse" or "mouse" or "wired mouse" or "usb optical mouse" or
            "gaming mouse" or "optical mouse" or "有线鼠标" or "usb 鼠标" or "光电鼠标" or
            "usb input device" or "usb composite device" or "bluetooth hid device" or "bluetooth keyboard" or
            "bluetooth mouse" or "hid keyboard filter device" or "hid-compliant keyboard" or
            "hid 键盘设备" or "符合 hid 标准的鼠标" or "usb 输入设备" or "usb 复合设备" or
            "蓝牙键盘" or "蓝牙鼠标" or "无线键盘" or "无线鼠标" or "usb 键盘" => "",
            _ => name
        };
    }

    public static bool OtherUsage(string hardwareId) => hardwareId.ToUpperInvariant() is
        "HID_DEVICE_UP:000D_U:0005" or "HID_DEVICE_UP:000D_U:0004" or "HID_DEVICE_UP:000D_U:0002" or
        "HID_DEVICE_UP:0001_U:0004" or "HID_DEVICE_UP:0001_U:0005";

    public static bool InternalTransport(string? service, bool direct) =>
        string.Equals(service, direct ? "i8042prt" : "hidi2c", StringComparison.OrdinalIgnoreCase);

    public static InputFunctions Function(DeviceKind? kind) => kind switch
    {
        DeviceKind.Mouse => InputFunctions.Mouse,
        DeviceKind.Keyboard => InputFunctions.Keyboard,
        _ => InputFunctions.None
    };

    private static string NormalizeProduct(string product) => string.Join(" ",
        product.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // Match the selected USB name only. An interface name must not override a receiver's identity.
    public static bool IsWiredFs68(string product) => NormalizeProduct(product) is
        "flydigi fs68" or "flydigi fs68 gaming keyboard" or "flydigi fs68 multi-hall gaming keyboard";

    public static bool IsF99(string product) => NormalizeProduct(product.Replace('-', ' ')) is
        "aula f99" or "aula f99 3.0" or "aula f99 5.0" or "aula f99 bt3.0" or "aula f99 bt5.0"
        or "aula f99 2.4g" or "aula f99 dongle" or "aula f99 2.4g dongle" or "aula f99 keyboard"
        or "aula f99 2.4g wireless receiver" or "aula f99 2.4g receiver";

    public static string? WirelessKeyboard(string product) => IsF99(product) ? "AULA F99" :
        NormalizeProduct(product) switch
        {
            "aigo n18max" => "aigo N18max",
            "aula s100" or "aula-s100" or "aula s100 keyboard" or
            "aula-s100_1" or "aula-s100_2" or "aula-s100_3" => "AULA S100",
            "acer okr232" or "okr232" or "acer okr232 keyboard" => "Acer OKR232",
            "aula s98" or "aula s98 keyboard" or "aula s98 bt" or "aula s98 5.0" or
            "aula-s98" or "aula-s98 3.0" or "aula-s98 5.2" or "aula s98 3.0" or "aula s98 5.2" => "AULA S98",
            "xiaomi mk71 pro" or "xiaomi mechanical keyboard mk71 pro" or "mk71 pro" => "Xiaomi MK71 Pro",
            _ => null
        };

    // This Bluetooth name does not identify a unique brand or USB receiver.
    public static string? BluetoothKeyboard(string product) =>
        NormalizeProduct(product) is "v83p-1" or "v83p-2" or "v83p-3" ? "V83P" : WirelessKeyboard(product);

    public static bool IsG2(string product) => NormalizeProduct(product.Replace('-', ' ')).Replace(" ", "") is
        "hecateg2" or "edifierhecateg2" or "hecateg2无线版" or "hecateg2wireless7.1" or
        "hecateg2wireless" or "hecateg2无线7.1" or "hecateg2专业版" or "hecateg2pro";

    // Product strings may omit both the vendor and the device class.
    public static string? KnownModel(string product) => NormalizeProduct(product) switch
    {
        "razer deathadder v3 pro" or "deathadder v3 pro" => "Razer DeathAdder V3 Pro",
        "pro x rapid" or "pro x tkl rapid" or "logitech pro x rapid" or "logitech pro x tkl rapid" or
        "logitech g pro x tkl rapid" or "logitech g pro x rapid" => "PRO X RAPID",
        "g502 hero" or "logitech g502 hero" => "G502 HERO",
        "g502 se hero" => "G502 SE HERO",
        _ => null
    };

    public static DeviceKind? NamedKind(string product)
    {
        if (WirelessKeyboard(product) != null) return DeviceKind.Keyboard;
        if (KnownModel(product) is string known)
            return known == "PRO X RAPID" ? DeviceKind.Keyboard : DeviceKind.Mouse;
        string text = product.ToLowerInvariant();
        bool keyboard = text.Contains("keyboard") || text.Contains("键盘");
        bool mouse = text.Contains("mouse") || text.Contains("鼠标") || text.Contains("trackball") ||
            text.Contains("轨迹球") || text.Contains("g502");
        // Keychron also makes mice. A brand alone cannot resolve a composite device.
        if (!keyboard && !mouse && text.StartsWith("keychron ", StringComparison.Ordinal))
        {
            string model = text.Substring(9).TrimStart();
            if (model.Length >= 2 && char.IsDigit(model[1]))
            {
                keyboard = "qkvcs".Contains(model[0]);
                mouse = model[0] == 'm';
            }
        }
        return mouse == keyboard ? null : mouse ? DeviceKind.Mouse : DeviceKind.Keyboard;
    }

    public static readonly BatteryDevice BuiltIn = new("internal:keyboard", "", DeviceKind.Keyboard,
        null, Connection.BuiltIn);
}

[Flags]
enum InputFunctions { None = 0, Mouse = 1, Keyboard = 2, Other = 4 }

// Collect every function before assigning one identity to a physical device.
// A receiver is handled separately by its protocol, including per-slot devices.
sealed class PhysicalInput(string id)
{
    public InputFunctions Functions { get; private set; }
    private string product = "";
    private int priority;
    private bool conflicting;
    private bool internalPort;

    public void Observe(InputFunctions function, string parentName, string interfaceName, bool systemPort)
    {
        Functions |= function;
        internalPort |= systemPort;
        AddName(parentName.Trim(), 2);
        if (InputIdentity.Model(interfaceName).Length != 0) AddName(interfaceName.Trim(), 1);
    }

    private void AddName(string value, int rank)
    {
        if (value.Length == 0) return;
        if (InputIdentity.Model(value).Length > 0) rank += 2;
        if (InputIdentity.KnownModel(value) != null || InputIdentity.IsF99(value)) rank += 2;
        if (rank > priority)
        {
            product = value;
            priority = rank;
            conflicting = false;
        }
        else if (rank == priority && !product.Equals(value, StringComparison.OrdinalIgnoreCase))
            conflicting = true;
    }

    public BatteryDevice? Resolve(bool mobile)
    {
        bool mouse = (Functions & InputFunctions.Mouse) != 0;
        bool keyboard = (Functions & InputFunctions.Keyboard) != 0;
        if (!mouse && !keyboard) return null;

        if (id.StartsWith(@"ACPI\", StringComparison.OrdinalIgnoreCase))
            return mobile && internalPort && Functions == InputFunctions.Keyboard ? InputIdentity.BuiltIn : null;

        string? code = UsbProfiles.HardwareId(id);
        // The boot keyboard function alone also occurs on standalone mice.
        if (code == "1EA7:0066" && keyboard && !internalPort && !conflicting &&
            InputIdentity.NamedKind(product) == DeviceKind.Keyboard)
            return new("usb:" + id,InputIdentity.WirelessKeyboard(product) == "aigo N18max" ? "aigo N18max" : "",
                DeviceKind.Keyboard,null,Connection.Receiver,ShowReceiver:true);
        // ScanAsync replaces this fallback only after matching a unique battery interface.
        if (UsbProfiles.RazerModel(code) is string receiver)
            return new("usb:" + id, receiver, DeviceKind.Mouse, null,
                UsbProfiles.IsCable(code) ? Connection.Usb : Connection.Dongle);
        // G87 exposes an auxiliary mouse collection even when connected by cable.
        if (code == "41E4:2201" && keyboard)
            return new("usb:" + id, "MCHOSE G87", DeviceKind.Keyboard, null, Connection.Usb);
        if ((code is "3554:FB35" or "3554:FB36") && mouse && !Functions.HasFlag(InputFunctions.Other))
            return new("usb:" + id, "", DeviceKind.Mouse, null, code == "3554:FB36" ? Connection.Usb : Connection.Dongle);
        // A composite mouse can survive enumeration even when the vendor
        // collection is busy or absent. Its VID/PID doesn't tell us the model.
        if ((code is "249A:5C2F" or "248D:5B5F" or "1D57:FA65" or "32C2:0018" or "32C2:0027" or "088D:052F") &&
            Functions == (InputFunctions.Mouse | InputFunctions.Keyboard))
            return new("usb:" + id, "", DeviceKind.Mouse, null, Connection.Dongle);
        if (keyboard && !internalPort && !Functions.HasFlag(InputFunctions.Other))
        {
            if (code is "2717:50A9" or "2717:50A8")
                return new("usb:" + id, "Xiaomi MK71 Pro", DeviceKind.Keyboard, null, Connection.Usb);
            if (code == "2E3C:C365")
                return new("usb:" + id, "WIN 60 HE", DeviceKind.Keyboard, null, Connection.Wired);
            if (code == "4C4A:9002")
                return new("usb:" + id, "", DeviceKind.Keyboard, null, Connection.Dongle);
            if (!conflicting && InputIdentity.IsF99(product) && (UsbProfiles.Identify(id) == null || code is "3554:FA09" or "258A:010C"))
                return new("usb:" + id, "AULA F99", DeviceKind.Keyboard, null,
                    code == "3554:FA09" || product.IndexOf("2.4G", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    product.IndexOf("dongle", StringComparison.OrdinalIgnoreCase) >= 0 ? Connection.Dongle : Connection.Usb);
            if (code == "B6A4:4001" && mouse && !conflicting &&
                product.ToUpperInvariant() is "LB-M8" or "2.4G GAMING MOUSE")
                return new("usb:" + id, product.ToUpperInvariant() == "LB-M8" ? "LB-M8" : "",
                    DeviceKind.Mouse, null, Connection.Dongle);
        }
        if (code == "A8A5:2255" && mouse && !internalPort && !Functions.HasFlag(InputFunctions.Other))
            return new("usb:" + id, !conflicting && (product.ToUpperInvariant() is "EWEADN E7 PRO" or "EWEADN E7") ? product : "",
                DeviceKind.Mouse, null, Connection.Dongle);
        // 0138 is shared with unrelated products. Preserve normal input discovery until a match.
        if (code is not ("258A:0138" or "258A:010C") && UsbProfiles.Identify(id) != null) return null;
        string name = conflicting ? "" : product;
        string text = name.ToLowerInvariant();
        bool Has(params string[] words) => words.Any(text.Contains);
        var model = InputIdentity.KnownModel(name);
        // These IDs classify only. They never enable battery queries or vendor writes.
        if (code == "046D:C35B")
            return new("usb:" + id, "PRO X RAPID", DeviceKind.Keyboard, null, Connection.Wired);
        if (code is "1532:00B6" or "1532:00C2")
            return new("usb:" + id, "Razer DeathAdder V3 Pro", DeviceKind.Mouse, null, Connection.Usb);
        if (code == "1532:00C3")
            return new("usb:" + id, "Razer DeathAdder V3 Pro", DeviceKind.Mouse, null, Connection.Dongle);
        if (code == "1532:00B3") return null; // Shared HyperPolling dongle.
        if (Has("receiver", "dongle", "接收器", "unifying", "logi bolt", "transceiver", "kvm",
            "headset", "headphone", "耳机", "gamepad", "joystick", "controller", "手柄", "webcam",
            "microphone", "麦克风", "audio", "drawing tablet", "数位板")) return null;

        if (model == "PRO X RAPID")
            return new("usb:" + id, model, DeviceKind.Keyboard, null, Connection.Wired);
        if (model == "Razer DeathAdder V3 Pro")
            return new("usb:" + id, model, DeviceKind.Mouse, null, Connection.Usb);

        // C08B is shared by HERO and SE HERO. Keep the reported variant when available.
        bool hero = code == "046D:C08B" || model is "G502 HERO" or "G502 SE HERO";
        if (hero)
            return new("usb:" + id, Has("g502") ? name : "G502 HERO", DeviceKind.Mouse, null, Connection.Wired);

        bool fs68 = InputIdentity.IsWiredFs68(name);
        DeviceKind? hint = fs68 ? DeviceKind.Keyboard : InputIdentity.NamedKind(name);
        bool namedKeyboard = hint == DeviceKind.Keyboard;
        if ((Functions.HasFlag(InputFunctions.Other) || Has("touchpad", "touch pad", "trackpad", "触摸板",
            "触控板", "trackpoint", "touchscreen", "触摸屏")) && !namedKeyboard) return null;
        if (Has("keyboard", "键盘") && Has("mouse", "鼠标")) return null;
        if (mouse && keyboard && (hint == null || (priority < 3 && !Has("gaming", "机械键盘", "有线"))))
            return null;
        var kind = hint ?? (mouse ? DeviceKind.Mouse : DeviceKind.Keyboard);
        if (kind == DeviceKind.Mouse ? !mouse : !keyboard) return null;
        if (internalPort)
            return mobile && kind == DeviceKind.Keyboard && (!mouse || namedKeyboard) ? InputIdentity.BuiltIn : null;

        bool uncertain = Has("wireless", "bluetooth", "无线", "2.4g", "2.4 g", "双模", "三模",
            "lightspeed", "multimode", "multi-mode", "dual mode", "tri-mode");
        if (uncertain && mouse && keyboard && !namedKeyboard && !Has("g502")) return null;
        bool wired = !uncertain && (fs68 || Has("wired", "有线", "usb mouse", "usb optical mouse",
            "usb 鼠标", "usb keyboard", "usb 键盘"));
        return new("usb:" + id, InputIdentity.Model(name), kind, null, wired ? Connection.Wired : Connection.Usb);
    }
}
