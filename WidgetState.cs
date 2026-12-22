namespace DenoBattery;

enum Mood { Normal, Low, Recovered, Unknown }

sealed record WidgetState(BatteryDevice[] Rows, Mood Mood, int OnlineCount)
{
    public const int LowLimit = 20;
    public static WidgetState Empty => From([], []);

    public static WidgetState From(BatteryDevice[] devices, BatteryDevice[] previous)
    {
        var rows = ((DeviceKind[])Enum.GetValues(typeof(DeviceKind)))
            .Where(kind => kind != DeviceKind.Gamepad)
            .Where(kind => kind != DeviceKind.Earbuds || devices.Any(d => d.Kind == kind &&
                (d.Connection != Connection.Receiver || d.Percent.HasValue || d.ShowReceiver)))
            .Select(kind => devices.Where(d => d.Kind == kind)
                .OrderBy(d => !d.Live).ThenBy(d => d.Percent ?? 101)
                // A recognized external keyboard dongle has a useful status even
                // on a laptop. A sleeping, unidentified receiver does not.
                .ThenBy(d => !d.Online && d.Connection != Connection.Dongle && !d.ShowReceiver)
                .ThenBy(d => d.Connection == Connection.BuiltIn).ThenBy(d => !d.Online)
                .ThenBy(d => d.Name.Length == 0).ThenBy(d => d.Id, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()
            ?? new BatteryDevice("", "", kind, null))
            .Concat(devices.Where(d => d.Kind == DeviceKind.Gamepad && d.Online)
                .OrderBy(d => d.Id, StringComparer.OrdinalIgnoreCase)).ToArray();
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
