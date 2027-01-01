using System.Globalization;

namespace DenoBattery;

enum Language { System, Chinese, English }

// Resolve text on the UI thread. Device readings keep their original names
// so switching languages also updates placeholders and cached readings.
readonly record struct UiText(bool English)
{
    public static UiText For(Language language, CultureInfo? system = null) => new(language switch
    {
        Language.Chinese => false,
        Language.English => true,
        _ => (system ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName != "zh"
    });

    public string App => English ? "Deno" : "电乃";
    public string SkinName(WidgetSkin skin) => skin == WidgetSkin.Christmas
        ? (English ? "Christmas" : "圣诞") : (English ? "Original" : "原版");
    public string Title(Mood mood, bool reading) => reading ? (English ? "Checking…" : "正在读取")
        : mood switch
        {
            Mood.Low => English ? "Battery low" : "该充电啦",
            Mood.Recovered => English ? "Recovered" : "电量恢复",
            Mood.Unknown => English ? "No data" : "等待读数",
            _ => English ? "All good" : "电量正常"
        };

    public string Demo => English ? "Demo" : "演示";

    public string Reading(bool reading) => reading ? (English ? "Checking" : "读取中")
        : English ? "Unknown" : "未知";

    public string DeviceName(BatteryDevice device) =>
        !string.IsNullOrWhiteSpace(device.Name) ? device.Name : device.Kind switch
        {
            DeviceKind.Gamepad => (English ? "Gamepad" : "手柄") +
                (device.Id.StartsWith("xinput:", StringComparison.Ordinal) ? " " + device.Id.Substring(7) : ""),
            DeviceKind.Mouse => English ? "Mouse" : "鼠标",
            DeviceKind.SharedReceiver => English ? "USB receiver" : "键鼠接收器",
            DeviceKind.Keyboard => English ? "Keyboard" : "键盘",
            _ => English ? "Headset" : "耳机"
        };

    public string Connected => English ? "Connected" : "设备已连接";
    public string History => English ? "Last reading" : "上次读数";
    public string Last => English ? "Last" : "上次";
    public string? ConnectionLabel(BatteryDevice d) => d.Connection switch
    {
        Connection.Device when d.Kind == DeviceKind.Gamepad => d.Band switch
        {
            ChargeBand.Empty => English ? "Empty" : "电量耗尽",
            ChargeBand.Critical => English ? "Critical" : "电量极低",
            ChargeBand.Low => English ? "Low" : "电量低",
            ChargeBand.Medium => English ? "Medium" : "电量中等",
            ChargeBand.Full => English ? "Full" : "电量充足",
            _ => English ? "Connected" : "已连接"
        },
        Connection.Receiver when d.ShowReceiver && d.Kind == DeviceKind.Keyboard && d.Name == "AULA S98" =>
            English ? "2.4G · Fn+B for level" : "2.4G · Fn+B 看电量",
        Connection.Receiver when d.ShowReceiver => English ? "Receiver connected" : "接收器已连接",
        Connection.Dongle => English ? "Battery unsupported" : "暂不支持读取电量",
        Connection.Bluetooth => English ? "Bluetooth connected" : "蓝牙已连接",
        Connection.Usb => English ? "USB connected" : "USB 已连接",
        Connection.BuiltIn => English ? "Built-in" : "内置",
        Connection.Wired => English ? "Wired" : "有线",
        Connection.Receiver when d.Kind == DeviceKind.Mouse => English ? "Waiting for mouse" : "等待鼠标响应",
        Connection.Receiver => English ? "Waiting for device" : "等待设备响应",
        _ => null
    };

    public string Description(BatteryDevice device, int? last = null)
    {
        if (device.Kind==DeviceKind.SharedReceiver)
        {
            string status=device.Percent is int n1 ? device.Level(n1) : (English ? "No reading" : "暂无电量");
            return DeviceName(device)+" · "+status+(English ? " · Mouse or keyboard unknown" : " · 无法区分鼠标或键盘");
        }
        if (device.Age != ReadingAge.Current) last = device.Percent;
        string value = device.Age == ReadingAge.Current && device.Percent is int n ? device.Level(n)
            : ConnectionLabel(device) is string connection && last is null ? connection
            : last is int previous ? (English ? "Last reading: " : "上次电量 ") + device.Level(previous)
            : English ? "Battery unknown" : "暂无电量";
        if (device.Connection == Connection.Dongle && device.Percent == null && last == null)
            value = (English ? "USB receiver · " : "接收器已连接 · ") + value;
        if (device is { Kind:DeviceKind.Keyboard, Connection:Connection.Receiver, ShowReceiver:true, Percent:null }
            && last == null && UsbProfiles.HardwareId(device.Id) == "1A2C:7FFF")
        {
            if (device.Name == "AULA S98")
                value = English ? "2.4G · Fn+B shows charge on F1–F10" : "2.4G · 按 Fn+B 查看 F1–F10 电量灯";
            else if (device.Name == "AULA S100")
                value += English ? " · Check the low battery light or try Bluetooth" : " · 可看低电量灯，或切换蓝牙尝试读取";
            else if (device.Name.Length == 0)
                value += English ? " · Fn+B on AULA S98 · Bluetooth on S100" :
                    " · 若为狼蛛 S98，按 Fn+B 看电量灯。若为 S100，可用蓝牙查看电量";
        }
        if (device is {Kind:DeviceKind.Keyboard,Connection:Connection.Receiver,ShowReceiver:true,Percent:null}
            && last == null && UsbProfiles.HardwareId(device.Id) == "25A7:FA70")
            value += English ? " · If your keyboard supports Bluetooth, try it for battery readings" :
                " · 若键盘支持蓝牙，可切换到蓝牙尝试读取电量";
        if (device is {Kind:DeviceKind.Earbuds,Name:"AULA G7",Connection:Connection.Receiver,
                ShowReceiver:true,Percent:null} && last == null)
            value += English ? " · No battery reading. A slow red blink means low battery" :
                " · 暂无耳机电量，红灯慢闪表示电量低";
        if (device is {Kind:DeviceKind.Earbuds,Name:"HECATE G2",Connection:Connection.Receiver,
                ShowReceiver:true,Percent:null} && last == null && UsbProfiles.HardwareId(device.Id) == "35BB:A009")
            value += English ? " · No battery reading. For G2 Wireless 7.1 try Bluetooth" :
                " · 暂无耳机电量，若为无线 7.1 版可尝试蓝牙";
        return $"{DeviceName(device)} · {value}";
    }

    public string Tip(bool demo) => English ? (demo ? "Deno · Demo" : "Deno · Device batteries")
        : demo ? "电乃 · 演示模式" : "电乃 · 桌面电量";
    public string Empty => English ? "No devices found" : "未找到设备";
    public string Visibility(bool visible) => English ? (visible ? "Hide panel" : "Show panel")
        : visible ? "隐藏面板" : "显示面板";
    public string Reset => English ? "Reset position" : "重置位置";
    public string Startup => English ? "Start at sign-in" : "登录时自动启动";
    public string Automatic => English ? "Use Windows language" : "跟随 Windows";
    public string Refresh(bool demo) => English ? (demo ? "Next expression (demo)" : "Refresh batteries")
        : demo ? "下一种表情（演示）" : "刷新电量";
    public string Exit => English ? "Quit Deno" : "退出电乃";
    public string StartupError => English ? "Couldn’t change the sign-in setting. You can still start Deno manually."
        : "无法更改登录自启。仍可手动启动电乃。";
    public string SaveError => English ? "Couldn’t save your language. It will apply until you quit Deno."
        : "无法保存语言偏好。所选语言仅在本次运行期间生效。";
    public string WindowsOnly => English ? "Deno requires Windows." : "电乃需要在 Windows 上运行。";
    public string LaunchError => English ? "Deno couldn’t start" : "电乃 · 启动失败";
}
