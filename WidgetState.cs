namespace DenoBattery;

enum Mood { Normal, Low, Recovered, Unknown }

sealed record WidgetState(BatteryDevice[] Rows, Mood Mood, int OnlineCount)
{
    public const int LowLimit = 20;
    public static WidgetState Empty => From([], []);

    static int RowPriority(BatteryDevice d)
    {
        if (d.HasReading && d.Age == ReadingAge.Current) return 0;
        if (d.HasReading && d.Age == ReadingAge.Recent) return 1;
        if (d.Live && d.Connection != Connection.BuiltIn &&
            (d.Online || d.ShowReceiver || d.Connection == Connection.Dongle)) return 2;
        // A laptop's built-in row has no battery. Keep the external keyboard's
        // explicitly labelled last reading only while its receiver is present.
        if (d is {Kind:DeviceKind.Keyboard, Connection:Connection.Receiver, ShowReceiver:true}) return 3;
        if (d.Connection == Connection.BuiltIn) return 4;
        return d.Live ? 5 : 6;
    }

    public static WidgetState From(BatteryDevice[] devices, BatteryDevice[] previous)
    {
        var rows = ((DeviceKind[])Enum.GetValues(typeof(DeviceKind)))
            .Where(kind => kind is not (DeviceKind.Gamepad or DeviceKind.SharedReceiver))
            .Where(kind => kind != DeviceKind.Earbuds || devices.Any(d => d.Kind == kind &&
                (d.Connection != Connection.Receiver || d.Percent.HasValue || d.ShowReceiver)))
            .Select(kind => devices.Where(d => d.Kind == kind)
                .OrderBy(RowPriority).ThenBy(d => d.Percent ?? 101)
                .ThenBy(d => d.Connection == Connection.BuiltIn).ThenBy(d => !d.Online)
                .ThenBy(d => d.Name.Length == 0).ThenBy(d => d.Id, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()
            ?? new BatteryDevice("", "", kind, null))
            .Concat(devices.Where(d => d.Kind == DeviceKind.Gamepad && d.Online)
                .OrderBy(d => d.Id, StringComparer.OrdinalIgnoreCase)).ToArray();
        // Use an empty slot only. A shared receiver never stands in for a known
        // peripheral or confirms the identity of a missing mouse or keyboard.
        int free=Array.FindIndex(rows,d=>d.Id.Length==0 && d.Kind is DeviceKind.Mouse or DeviceKind.Keyboard);
        if (free>=0 && devices.Where(d=>d.Kind==DeviceKind.SharedReceiver)
            .OrderByDescending(d=>d.HasReading).ThenBy(d=>d.Id,StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } shared)
            rows[free]=shared;
        // Only a new reading for the same device can count as recovery.
        var mood = rows.Any(d => d.Low) ? Mood.Low
            : rows.All(d => !d.Live || !d.HasReading) ? Mood.Unknown
            : rows.Any(d => d.Age == ReadingAge.Current && d.Percent > LowLimit && previous.Any(old =>
                old.Id.Equals(d.Id, StringComparison.OrdinalIgnoreCase) && old.Percent <= LowLimit))
              ? Mood.Recovered : Mood.Normal;
        // A USB receiver alone does not prove that its mouse is awake.
        // A Bluetooth headset has a connection signal independent of battery.
        int online = devices.Where(d => d.Online)
            .Select(d => d.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return new(rows, mood, online);
    }

    public static BatteryDevice[] Demo(int phase) =>
    [
        new("demo-mouse", "ATK Zero", DeviceKind.Mouse, phase switch { 1 => 12, 2 => 64, 3 => null, _ => 80 }),
        new("demo-keyboard", "", DeviceKind.Keyboard, phase == 3 ? null : 42),
        new("demo-audio", "", DeviceKind.Earbuds, phase == 3 ? null : 96)
    ];
}
