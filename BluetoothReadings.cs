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
        public int? Level, SystemLevel;
        public bool SystemConflict;
        public string? Address;
        public bool LowEnergy, Ambiguous;
    }

    private readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);

    internal bool HasContainer(Guid id) => entries.ContainsKey("bluetooth:" + id);

    public void Observe(string id, string nodeId, DeviceKind? kind, string name, int? level,
        bool explicitKind = false, int? systemLevel = null)
    {
        if (!entries.TryGetValue(id, out var item))
            entries.Add(id, item = new Entry());
        if (explicitKind) item.Categories |= InputIdentity.Function(kind);
        else item.Functions |= InputIdentity.Function(kind);
        if (level is >= 0 and <= 100)
        {
            item.Ambiguous |= item.Level.HasValue && item.Level != level;
            item.Level = level;
        }
        if (systemLevel is >= 0 and <= 100)
        {
            item.SystemConflict |= item.SystemLevel.HasValue && item.SystemLevel != systemLevel;
            item.SystemLevel = systemLevel;
        }
        string? address = Address(nodeId);
        if (address != null)
        {
            item.Ambiguous |= item.Address != null && item.Address != address;
            item.Address = address;
            item.LowEnergy |= nodeId.StartsWith(@"BTHLE\DEV_",StringComparison.OrdinalIgnoreCase);
        }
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

    internal IEnumerable<(string Id, ulong Address, string Model)> MissingBatteries()
    {
        foreach (var pair in entries)
        {
            var item = pair.Value;
            var model = BluetoothBatteryService.Model(item.Name);
            if (!item.LowEnergy || item.Ambiguous || Level(item) != null || item.Address == null || model == null) continue;
            ulong address = Convert.ToUInt64(item.Address,16);
            if (address == 0) continue;
            var functions = item.Categories | item.Functions;
            if (BluetoothBatteryService.IsAudio(model) ? functions == InputFunctions.None :
                functions is InputFunctions.None or InputFunctions.Keyboard ||
                (item.Categories == InputFunctions.Keyboard && item.Functions == (InputFunctions.Mouse | InputFunctions.Keyboard)))
                yield return (pair.Key,address,model);
        }
    }

    // Prefer the dedicated Bluetooth value regardless of PnP enumeration order.
    private static int? Level(Entry item) => item.Ambiguous ? null : item.Level ??
        (item.SystemConflict || item.Address == null ? null : item.SystemLevel);

    public void Apply(List<BatteryDevice> devices)
    {
        foreach (var pair in entries)
        {
            var item = pair.Value;
            if (Level(item) is not int level) continue;
            if (item.Address != null)
            {
                int i = devices.FindIndex(d => d.Kind == DeviceKind.Earbuds && d.Id == "headset:" + item.Address);
                if (i >= 0)
                {
                    devices[i] = devices[i] with { Percent = level };
                    continue;
                }
                int k = devices.FindIndex(d => d.Kind == DeviceKind.Keyboard &&
                    d.Id == "bt-keyboard:" + item.Address);
                if (k >= 0)
                {
                    devices[k] = devices[k] with { Percent = level };
                    continue;
                }
            }
            // A macro interface may enumerate before the mouse. Prefer an unambiguous
            // Windows category, then a single function, then a matching product hint.
            var functions = item.Categories != InputFunctions.None ? item.Categories : item.Functions;
            // Multiple vendors use this pairing name. It identifies a keyboard
            // function, not a model, receiver or vendor command.
            bool kb = item.LowEnergy && item.Address != null && item.Address != "000000000000" &&
                item.Name.Trim().Equals("BT5.0 KB",StringComparison.OrdinalIgnoreCase);
            DeviceKind? kind = functions switch
            {
                InputFunctions.Mouse => DeviceKind.Mouse,
                InputFunctions.Keyboard => DeviceKind.Keyboard,
                _ when kb => DeviceKind.Keyboard,
                InputFunctions.Mouse | InputFunctions.Keyboard => InputIdentity.NamedKind(item.Name),
                _ => BluetoothBatteryService.IsAudio(BluetoothBatteryService.Model(item.Name)) ? DeviceKind.Earbuds :
                    InputIdentity.BluetoothKeyboard(item.Name) != null ? DeviceKind.Keyboard : null
            };
            if (kind.HasValue)
                devices.Add(new(pair.Key, item.Name, kind.Value, level));
        }
    }
}
