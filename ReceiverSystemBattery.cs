#if NETFRAMEWORK
using Windows.Devices.Enumeration;
#endif

namespace DenoBattery;

static partial class DeviceReader
{
    internal sealed record ReceiverSource(string Parent, string Id, DeviceKind Kind);
    static readonly PropertyKey UsbBatteryLife = new(new("49cd1f76-5626-4b17-a4e8-18b4aa1a2213"),10);

    static Guid ReceiverContainer(string parent)
    {
        if (!parent.StartsWith(@"USB\VID_",StringComparison.OrdinalIgnoreCase) ||
            parent.IndexOf("&MI_",StringComparison.OrdinalIgnoreCase) >= 0 ||
            CM_Locate_DevNodeW(out var node,parent,0) != 0 || !IsConnected(node)) return Guid.Empty;
        return Container(node);
    }

    // Windows exposes BatteryLife as a byte, with 101 and above reserved
    // for unknown status. A missing property must never become a zero.
    internal static int? ContainerLevel(Guid requested,string returned,object? connected,object? level) =>
        requested != Guid.Empty && requested != SystemContainer && Guid.TryParse(returned,out var id) &&
        id == requested && connected is true && level is byte n && n <= 100 ? n : null;

    static async Task<int?> ReadContainerBattery(string parent,Guid id)
    {
#if NETFRAMEWORK
        // A USB driver may put PKEY_Devices_BatteryLife directly on the
        // physical device instead of publishing it on the container.
        if (CM_Locate_DevNodeW(out var node,parent,0) != 0 || !IsConnected(node) || Container(node) != id)
            return null;
        var raw = new byte[1];
        if (ReadProperty(node,UsbBatteryLife,3,raw,out uint size) && size == 1 && raw[0] <= 100)
            return raw[0];
        const string connected = "System.Devices.Connected", battery = "System.Devices.BatteryLife";
        using var deadline = new CancellationTokenSource(850);
        var result = await G2Battery.Complete(DeviceInformation.CreateFromIdAsync(
            id.ToString("B"),new[]{connected,battery},DeviceInformationKind.DeviceContainer),deadline.Token);
        if (result == null || !result.Properties.TryGetValue(connected,out var online) ||
            !result.Properties.TryGetValue(battery,out var value)) return null;
        return ContainerLevel(id,result.Id,online,value);
#else
        await Task.CompletedTask;
        return null;
#endif
    }

    // Match the current physical parent, not the VID/PID, brand or row order.
    // No discovery, pairing or vendor request. Never substitute a BT reading.
    internal static async Task FillReceiverLevels(List<BatteryDevice> devices, List<ReceiverSource> sources,
        Func<string,Guid> container, Func<string,Guid,Task<int?>> read, Action<string> diagnostic)
    {
        if (sources.Count == 0) return;
        var groups = sources.GroupBy(s => container(s.Parent)).ToArray();
        var pending = new List<Task<(ReceiverSource Source, Guid Id, int? Level, ProbeIssue Issue)>>();
        void Miss(ReceiverSource source, ProbeIssue issue)
        {
            if (UsbProfiles.HardwareId(source.Parent) is string code)
                diagnostic($"{code}  WindowsBattery  无有效读数 / no valid reply  {new ProbeEvidence(Issue:issue).Summary}");
        }
        foreach (var group in groups)
        {
            if (group.Key == Guid.Empty || group.Key == SystemContainer || group.Count() != 1 ||
                devices.Any(d => d.Id.Equals("bluetooth:" + group.Key,StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var item in group.Where(s => devices.Any(d => Matches(d,s))))
                    Miss(item,group.Key == Guid.Empty ? ProbeIssue.Unavailable : ProbeIssue.Ambiguous);
                continue;
            }
            var source = group.Single();
            if (!devices.Any(d => Matches(d,source))) continue;
            pending.Add(TryRead(source,group.Key));
        }
        foreach (var (source,id,level,issue) in await Task.WhenAll(pending))
        {
            if (container(source.Parent) != id) { Miss(source,ProbeIssue.Changed); continue; }
            int index = devices.FindIndex(d => Matches(d,source));
            if (index < 0) continue;
            string code = UsbProfiles.HardwareId(source.Parent)!;
            if (level is >= 0 and <= 100)
            {
                diagnostic($"{code}  WindowsBattery  {source.Kind} {level}%");
                devices[index] = devices[index] with {Percent=level,ShowReceiver=false};
            }
            else Miss(source,issue);
        }

        static bool Matches(BatteryDevice d,ReceiverSource source) =>
            d.Id.Equals(source.Id,StringComparison.OrdinalIgnoreCase) && d.Kind == source.Kind &&
            d.Connection == Connection.Receiver && !d.HasReading && d.Age == ReadingAge.Current &&
            UsbProfiles.HardwareId(source.Id) == UsbProfiles.HardwareId(source.Parent) &&
            (source.Kind == DeviceKind.Keyboard && UsbProfiles.HardwareId(source.Parent) is "25A7:FA70" or "1A2C:7FFF" or "0C45:FEFE" ||
             source.Kind == DeviceKind.Mouse && UsbProfiles.HardwareId(source.Parent) == "2B89:0043");

        async Task<(ReceiverSource,Guid,int?,ProbeIssue)> TryRead(ReceiverSource source,Guid id)
        {
            try { return (source,id,await read(source.Parent,id),ProbeIssue.NoValue); }
            catch (Exception error) { return (source,id,null,ProbeEvidence.Failure(error)); }
        }
    }
}
