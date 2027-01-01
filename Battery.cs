namespace DenoBattery;

enum DeviceKind { Mouse, Keyboard, Earbuds, Gamepad, SharedReceiver }

enum Connection { Device, Receiver, Wired, Usb, BuiltIn, Dongle, Bluetooth }
enum ReadingAge { Current, Recent, Historical }

record BatteryDevice(string Id, string Name, DeviceKind Kind, int? Percent,
    Connection Connection = Connection.Device, ReadingAge Age = ReadingAge.Current, bool Estimated = false,
    bool ShowReceiver = false, ChargeBand? Band = null)
{
    internal bool PollSkipped { get; init; }
    public string Level(int value) => (Estimated ? "~" : "") + value + "%";
    public bool HasReading => Percent.HasValue || Band.HasValue;
    public bool Low => Live && (Percent <= WidgetState.LowLimit || Band is ChargeBand.Empty or ChargeBand.Critical or ChargeBand.Low);
    public bool Live => Age != ReadingAge.Historical;
    public bool ConnectionOnly => Connection is Connection.Wired or Connection.Usb or Connection.BuiltIn;
    public bool Online => Id.Length != 0 && Kind != DeviceKind.SharedReceiver && (Connection == Connection.Bluetooth && Age == ReadingAge.Current ||
        (Kind is DeviceKind.Earbuds or DeviceKind.Gamepad) && Connection == Connection.Device ||
        ConnectionOnly || Live && Percent.HasValue);
}

// Only raw, successful samples advance the timestamp. Never transfer a reading
// across receivers or from one keyboard to another merely because the kind matches.
sealed class ReadingHistory
{
    private readonly Dictionary<string, (BatteryDevice Sample, long At)> samples =
        new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<BatteryDevice> Samples => samples.Values.Select(s => s.Sample);

    public void Restore(BatteryDevice receiver, int percent, long now)
    {
        if (receiver.Connection != Connection.Receiver || percent is < 0 or > 100) return;
        if (!samples.ContainsKey(receiver.Id)) samples.Add(receiver.Id, (receiver with { Name = InputIdentity.IsAtk(receiver.Id) ? "ATK Zero" : receiver.Name, Percent = percent }, now - 90_000));
    }

    public BatteryDevice[] Merge(BatteryDevice[] raw, long now)
    {
        List<BatteryDevice> result = [];
        foreach (var d in raw)
        {
            if (d.Kind is DeviceKind.Gamepad or DeviceKind.SharedReceiver || UsbProfiles.HardwareId(d.Id)=="1A2C:8FFF") result.Add(d);
            else if (d.Percent is >= 0 and <= 100 && d.Age == ReadingAge.Current)
            {
                samples[d.Id] = (d, now);
                result.Add(d);
            }
            else if (!d.ConnectionOnly &&
                samples.TryGetValue(d.Id, out var last) && last.Sample.Kind == d.Kind)
            {
                // An audio dongle may stay plugged in after the headset is switched off.
                if (d.Kind == DeviceKind.Earbuds && d.Connection == Connection.Receiver &&
                    now - last.At >= (UsbProfiles.IsSlowAudio(UsbProfiles.HardwareId(d.Id)) ? 300_000 : 90_000))
                {
                    samples.Remove(d.Id);
                    result.Add(d);
                }
                else result.Add(last.Sample with {
                    Age = Age(now - last.At),
                    // Presence comes from this scan, never from the cached reading.
                    ShowReceiver = d.ShowReceiver,
                    Connection = d.Connection == Connection.Receiver ? d.Connection : last.Sample.Connection
                });
            }
            else result.Add(d);
        }
        // A failed enumeration can drop the entire device, even its ID. Keep the
        // newest sample only when no replacement of the same kind is present.
        foreach (var group in samples.Values.GroupBy(x => x.Sample.Kind))
        {
            if (group.Key == DeviceKind.Earbuds || raw.Any(d => d.Kind == group.Key)) continue;
            var last = group.OrderByDescending(x => x.At).First();
            result.Add(last.Sample with { Age = Age(now - last.At), ShowReceiver = false });
        }
        return result.ToArray();
    }

    static ReadingAge Age(long elapsed) => elapsed < 90_000 ? ReadingAge.Recent : ReadingAge.Historical;
}
