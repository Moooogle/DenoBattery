using System.Text;

namespace DenoBattery;

static class UsbDiagnostics
{
    // Only run on explicit --check-usb. No full HID path, serial number,
    // Bluetooth address, raw reports, saved readings, or registry changes.
    public static int Run()
    {
        try
        {
            var lines = new List<string>
            {
                "电乃 USB 兼容性检查 / Deno USB check",
                "只列本次查询结果，不使用历史电量。Live samples only.",
                "VID:PID  UsagePage:Usage  Input/Output/Feature (bytes)"
            };
            DeviceReader.ScanAsync(lines.Add).GetAwaiter().GetResult();
            File.WriteAllLines("Deno-USB.txt", lines, new UTF8Encoding(true));
            return 0;
        }
        catch (Exception) { return 1; }
    }
}
