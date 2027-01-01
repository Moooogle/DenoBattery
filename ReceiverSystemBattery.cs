#if NETFRAMEWORK
using Windows.Devices.Enumeration;
#endif

namespace DenoBattery;

static partial class DeviceReader
{
    internal sealed record ReceiverSource(string Parent, string Id, DeviceKind Kind, HidPort[]? Ports = null);
    internal readonly record struct HidBattery(string Parent,Guid ContainerId,int? Node,int? Interface,
        int? Function = null);
    static readonly PropertyKey UsbBatteryLife = new(new("49cd1f76-5626-4b17-a4e8-18b4aa1a2213"),10);
    static readonly PropertyKey UsbBatteryPlusCharging = new(UsbBatteryLife.Format,22);

    static Guid ReceiverContainer(string parent)
    {
        if (!parent.StartsWith(@"USB\VID_",StringComparison.OrdinalIgnoreCase) ||
            parent.IndexOf("&MI_",StringComparison.OrdinalIgnoreCase) >= 0 ||
            CM_Locate_DevNodeW(out var node,parent,0) != 0 || !IsConnected(node)) return Guid.Empty;
        return Container(node);
    }

    // Only BatteryPlusCharging encodes a charging percentage in 101..200.
    // BatteryLife has a different sentinel, and neither property defaults to 0.
    internal static int? WindowsLevel(object? life,object? combined) =>
        life is byte level && level <= 100 ? level :
        combined is byte encoded && encoded <= 200 ? encoded > 100 ? encoded - 100 : encoded : null;

    internal static int? ContainerLevel(Guid requested,string returned,object? connected,object? level,object? combined=null) =>
        requested != Guid.Empty && requested != SystemContainer && Guid.TryParse(returned,out var id) &&
        id == requested && connected is true ? WindowsLevel(level,combined) : null;

    static int? NodeLevel(uint node)
    {
        var data = new byte[1];
        if (ReadProperty(node,UsbBatteryLife,3,data,out var size) && size == 1 && data[0] <= 100)
            return data[0];
        return ReadProperty(node,UsbBatteryPlusCharging,3,data,out size) && size == 1
            ? WindowsLevel(null,data[0]) : null;
    }

    static async Task<int?> ReadContainerBattery(string parent,Guid id)
    {
#if NETFRAMEWORK
        // A USB driver may put PKEY_Devices_BatteryLife directly on the
        // physical device instead of publishing it on the container.
        if (CM_Locate_DevNodeW(out var node,parent,0) != 0 || !IsConnected(node) || Container(node) != id)
            return null;
        if (NodeLevel(node) is int level) return level;
        const string connected = "System.Devices.Connected", battery = "System.Devices.BatteryLife";
        const string combined = "System.Devices.BatteryPlusCharging";
        using var deadline = new CancellationTokenSource(850);
        var result = await G2Battery.Complete(DeviceInformation.CreateFromIdAsync(
            id.ToString("B"),new[]{connected,battery,combined},DeviceInformationKind.DeviceContainer),deadline.Token);
        if (result == null || !result.Properties.TryGetValue(connected,out var online)) return null;
        result.Properties.TryGetValue(battery,out var value);
        result.Properties.TryGetValue(combined,out var charging);
        return ContainerLevel(id,result.Id,online,value,charging);
#else
        await Task.CompletedTask;
        return null;
#endif
    }

    // USBCCGP creates a distinct devnode between the HID collection and the
    // physical device. Match the hardware segment, never an instance suffix.
    internal static bool MatchesUsbFunction(string path,string function)
    {
        string tag = InterfaceTag(path);
        if (tag.Length == 0 || UsbProfiles.HardwareId(path) is not string code) return false;
        string prefix = @"USB\VID_" + code.Replace(":","&PID_") + "&" + tag.Trim() + @"\";
        return function.Length > prefix.Length && function.StartsWith(prefix,StringComparison.OrdinalIgnoreCase);
    }

    static int? UsbFunctionBattery(string path,uint child,string parent,Guid container)
    {
        if (CM_Get_Parent(out uint function,child,0) != 0 ||
            !CM_Get_Device_IDW(function,out var instance) || !MatchesUsbFunction(path,instance) ||
            CM_Get_Parent(out uint physical,function,0) != 0 ||
            !CM_Get_Device_IDW(physical,out var owner) || !parent.Equals(owner,StringComparison.OrdinalIgnoreCase) ||
            !IsConnected(function) || Container(function) != container) return null;
        if (NodeLevel(function) is not int level) return null;
        if (!IsConnected(function) || Container(function) != container ||
            CM_Get_Parent(out uint current,child,0) != 0 || current != function ||
            CM_Get_Parent(out uint root,function,0) != 0 || root != physical ||
            !CM_Get_Device_IDW(function,out var after) || !instance.Equals(after,StringComparison.OrdinalIgnoreCase))
            return null;
        return level;
    }

    // These are Windows PnP properties only. Never open a stream or request
    // an input report from a keyboard or a mouse.
    static HidBattery? ReadHidBattery(HidPort port)
    {
        if (UsbParent(port.Path,out uint node) is not string parent || !IsConnected(node)) return null;
        var container = Container(node);
        if (container == Guid.Empty || container == SystemContainer) return null;
        var bytes = new byte[1];
        byte? InterfaceValue(PropertyKey key)
        {
            uint size = 1;
            return CM_Get_Device_Interface_PropertyW(port.Path,ref key,out uint type,bytes,ref size,0) == 0 &&
                type == 3 && size == 1 ? bytes[0] : null;
        }
        var primary = InterfaceValue(UsbBatteryLife);
        int? onInterface = primary is <= 100 ? primary : WindowsLevel(null,InterfaceValue(UsbBatteryPlusCharging));
        int? onNode = NodeLevel(node);
        int? onFunction = UsbFunctionBattery(port.Path,node,parent,container);
        if (onInterface == null && onNode == null && onFunction == null) return null;
        if (!IsConnected(node) || Container(node) != container ||
            !parent.Equals(UsbParent(port.Path,out uint current),StringComparison.OrdinalIgnoreCase) || current != node)
            return null;
        return new(parent,container,onNode,onInterface,onFunction);
    }

    static (int? Level,ProbeIssue Issue,bool FunctionOnly) HidLevel(ReceiverSource source,Guid id,Func<HidPort,HidBattery?> read)
    {
        int? value = null;
        bool functionOnly = true;
        string? code = UsbProfiles.HardwareId(source.Parent);
        foreach (var port in source.Ports ?? [])
        {
            // Composite devices emulate other kinds of input. Only consult
            // the matching primary function and its known control collection.
            bool relevant = code switch {
                "35BB:A009" => port.Interface(3) && (port.Is(0xff02,2) || port.Is(12,1)),
                "0E6A:0110" => port.Interface(3) && port.Is(0xff02,2) || port.Interface(4) && port.Is(12,1),
                "2B89:0043" => port.Is(1,2) || port.Is(0xffb5,1),
                "1A2C:8FFF" => port.Interface(0) && port.Is(0xff02,2) || port.Interface(1) && port.Is(1,6) ||
                    port.Interface(2) && port.Is(1,2),
                "1EA7:0066" => source.Kind == DeviceKind.Keyboard && port.Is(1,6),
                "24AE:1462" => port.Interface(0) && port.Is(1,2) && port.Input==8 ||
                    port.Interface(1) && port.Is(0xff00,2) && port.Duplex(19) && port.Feature==0,
                "1A2C:7FFF" => port.Is(1,6) || port.Is(0xff01,1) ||
                    port.Interface(1) && port.Is(0xff01,0xff01) && port.Input == 4 && port.Output == 0 && port.Feature == 0,
                "25A7:FA70" => port.Is(1,6) || port.Is(0xff02,2) ||
                    port.Interface(1) && port.Is(0xff01,0) && port.Input == 8 && port.Output == 0 && port.Feature == 0,
                "0C45:FEFE" => port.Is(1,6) || port.Is(0xff60,0x61) && port.Interface(3),
                _ => false
            };
            if (!relevant || UsbProfiles.HardwareId(port.Path) != code) continue;
            HidBattery? result;
            try { result = read(port); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                return (null,ProbeEvidence.Failure(ex),false);
            }
            if (result is not { } sample) continue;
            if (sample.ContainerId != id || !source.Parent.Equals(sample.Parent,StringComparison.OrdinalIgnoreCase))
                return (null,ProbeIssue.Changed,false);
            if (sample.Node is >= 0 and <= 100 || sample.Interface is >= 0 and <= 100)
                functionOnly = false;
            foreach (var n in new[]{sample.Node,sample.Interface,sample.Function})
            {
                if (n is not (>= 0 and <= 100)) continue;
                if (value.HasValue && value != n) return (null,ProbeIssue.Ambiguous,false);
                value = n;
            }
        }
        return (value,value.HasValue ? ProbeIssue.None : ProbeIssue.NoValue,functionOnly);
    }

    // Match the current physical parent, not the VID/PID, brand or row order.
    // No discovery, pairing or vendor request. Never substitute a BT reading.
    internal static async Task FillReceiverLevels(List<BatteryDevice> devices, List<ReceiverSource> sources,
        Func<string,Guid> container, Func<string,Guid,Task<int?>> read, Action<string> diagnostic,
        Func<HidPort,HidBattery?>? readHid = null)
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
            else
            {
                Miss(source,issue);
                if (readHid == null || source.Ports == null) continue;
                var (child,reason,functionOnly) = HidLevel(source,id,readHid);
                if (container(source.Parent) != id) { Miss(source,ProbeIssue.Changed); continue; }
                if (child.HasValue)
                {
                    string origin = functionOnly ? "WindowsUsbFunction" : "WindowsHid";
                    diagnostic($"{code}  {origin}  {source.Kind} {child}%");
                    devices[index] = devices[index] with {Percent=child,ShowReceiver=false};
                }
                else diagnostic($"{code}  WindowsHid  无有效读数 / no valid reply  {new ProbeEvidence(Issue:reason).Summary}");
            }
        }

        static bool Matches(BatteryDevice d,ReceiverSource source) =>
            d.Id.Equals(source.Id,StringComparison.OrdinalIgnoreCase) && d.Kind == source.Kind &&
            d.Connection == Connection.Receiver && !d.HasReading && d.Age == ReadingAge.Current &&
            UsbProfiles.HardwareId(source.Id) == UsbProfiles.HardwareId(source.Parent) &&
            (source.Kind==DeviceKind.SharedReceiver && UsbProfiles.HardwareId(source.Parent)=="1A2C:8FFF" ||
             source.Kind == DeviceKind.Keyboard && UsbProfiles.HardwareId(source.Parent) is "25A7:FA70" or "1A2C:7FFF" or "0C45:FEFE" or "1EA7:0066" ||
             source.Kind == DeviceKind.Mouse && UsbProfiles.HardwareId(source.Parent) is "2B89:0043" or "24AE:1462" ||
             source.Kind == DeviceKind.Earbuds && (d.Name,UsbProfiles.HardwareId(source.Parent)) is
                 ("AULA G7","0E6A:0110") or ("HECATE G2","35BB:A009"));

        async Task<(ReceiverSource,Guid,int?,ProbeIssue)> TryRead(ReceiverSource source,Guid id)
        {
            try { return (source,id,await read(source.Parent,id),ProbeIssue.NoValue); }
            catch (Exception error) { return (source,id,null,ProbeEvidence.Failure(error)); }
        }
    }
}
