namespace DenoBattery;

// A Windows device can expose its category, name and battery on separate PnP
// nodes. Only join by a physical container or an exact Bluetooth address.
sealed class BluetoothReadings
{
    private sealed class Entry
    {
        public string Name = "";
        public InputFunctions Functions;
        public InputFunctions Categories;
        public int? Level;
        public string? Address;
    }

    private readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);

    public void Observe(string id, string nodeId, DeviceKind? kind, string name, int? level,
        bool explicitKind = false)
    {
        if (!entries.TryGetValue(id, out var item))
            entries.Add(id, item = new Entry());
        if (explicitKind) item.Categories |= InputIdentity.Function(kind);
        else item.Functions |= InputIdentity.Function(kind);
        if (level is >= 0 and <= 100) item.Level ??= level;
        string? address = Address(nodeId);
        if (address != null) item.Address = address;
        if (name.Length > 0 && (item.Name.Length == 0 || address != null)) item.Name = name;
    }

    private static string? Address(string id)
    {
        if (!id.StartsWith(@"BTHENUM\DEV_", StringComparison.OrdinalIgnoreCase) &&
            !id.StartsWith(@"BTHLE\DEV_", StringComparison.OrdinalIgnoreCase)) return null;
        int start = id.IndexOf('_') + 1;
        if (id.Length < start + 12 || (id.Length > start + 12 && id[start + 12] != '\\')) return null;
        string hex = id.Substring(start, 12);
        return hex.All(Uri.IsHexDigit) ? hex.ToUpperInvariant() : null;
    }

    public void Apply(List<BatteryDevice> devices)
    {
        foreach (var pair in entries)
        {
            var item = pair.Value;
            if (item.Level == null) continue;
            if (item.Address != null)
            {
                int i = devices.FindIndex(d => d.Kind == DeviceKind.Earbuds && d.Id == "headset:" + item.Address);
                if (i >= 0)
                {
                    devices[i] = devices[i] with { Percent = item.Level };
                    continue;
                }
                int k = devices.FindIndex(d => d.Kind == DeviceKind.Keyboard &&
                    d.Id == "bt-keyboard:" + item.Address);
                if (k >= 0)
                {
                    devices[k] = devices[k] with { Percent = item.Level };
                    continue;
                }
            }
            // A macro interface may enumerate before the mouse. Prefer an unambiguous
            // Windows category, then a single function, then a matching product hint.
            var functions = item.Categories != InputFunctions.None ? item.Categories : item.Functions;
            DeviceKind? kind = functions switch
            {
                InputFunctions.Mouse => DeviceKind.Mouse,
                InputFunctions.Keyboard => DeviceKind.Keyboard,
                InputFunctions.Mouse | InputFunctions.Keyboard => InputIdentity.NamedKind(item.Name),
                _ => InputIdentity.WirelessKeyboard(item.Name) != null ? DeviceKind.Keyboard : null
            };
            if (kind.HasValue)
                devices.Add(new(pair.Key, item.Name, kind.Value, item.Level));
        }
    }
}
