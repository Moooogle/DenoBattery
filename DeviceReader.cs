using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DenoBattery;

static partial class DeviceReader
{
    private static readonly Guid KeyboardClass = new("4d36e96b-e325-11ce-bfc1-08002be10318");
    private static readonly Guid MouseClass = new("4d36e96f-e325-11ce-bfc1-08002be10318");
    private static readonly PropertyKey ClassKey = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 10);
    private static readonly PropertyKey FriendlyName = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    private static readonly PropertyKey Description = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 2);
    private static readonly PropertyKey BusName = new(new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), 4);
    private static readonly PropertyKey ContainerId = new(new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);
    private static readonly PropertyKey BluetoothBattery = new(new("104ea319-6ee2-4701-bd47-8ddbf425bbe5"), 2);
    private static readonly PropertyKey BluetoothCategory = new(new("78c34fc8-104a-4aca-9ea4-524d52996e57"), 90);

    public static async Task<(BatteryDevice[] Devices, string[] Trace)> ReadAsync()
    {
        // Keep the completed scan with its own decisions. Opening feedback never polls hardware.
        var trace = new ScanTrace();
        var devices = await ScanAsync(trace.Add, false);
        return (devices, trace.Snapshot());
    }

    // A hub with many collections must not crowd the actual battery results out.
    internal sealed class ScanTrace
    {
        readonly List<string> details = [], results = [];
        public void Add(string line)
        {
            var list = line.Contains("  reply=") || line.Contains("  WindowsBattery  ") || line.Contains("  WindowsHid  ") ||
                line.Contains("  WindowsUsbFunction  ") || line.Contains("  G2Ble  ") ? results : details;
            if (list.Count < 100) list.Add(line);
        }
        public string[] Snapshot() => results.Concat(details).Take(100).ToArray();
    }

    // Extract only a two-digit interface number from the hardware segment.
    // Never search the suffix, which may contain a device instance or serial.
    internal static string InterfaceTag(string path)
    {
        int start = path.IndexOf('#') + 1;
        if (start == 0) return "";
        int end = path.IndexOf('#',start);
        int pos = start + 17;
        if (end < pos + 6 || !path.Substring(start,4).Equals("VID_",StringComparison.OrdinalIgnoreCase) ||
            UsbProfiles.HardwareId(path.Substring(start,17)) == null ||
            string.Compare(path,pos,"&MI_",0,4,StringComparison.OrdinalIgnoreCase) != 0 ||
            (pos + 6 < end && path[pos+6] != '&') ||
            !Uri.IsHexDigit(path[pos+4]) || !Uri.IsHexDigit(path[pos+5])) return "";
        return "  MI_" + path.Substring(pos+4,2).ToUpperInvariant();
    }

    public static async Task<BatteryDevice[]> ScanAsync(Action<string> diagnostic, bool usbOnly = true)
    {
        var compositeIds = new HashSet<string>();
        var bluetooth = new BluetoothReadings();
        var devices = ReadInputs(diagnostic, usbOnly, compositeIds, bluetooth);
        if (!usbOnly) Gamepads.AddConnected(devices);
        if (!usbOnly) await BluetoothBatteryService.Fill(devices, bluetooth.MissingBatteries(), BluetoothBatteryService.Read);
        BatteryDevice[] Finish()
        {
            if (!usbOnly)
            {
                G2Battery.AddAudioFallback(devices,DeviceIds("USB"));
                G2Battery.Refresh(devices,diagnostic);
            }
            return devices.ToArray();
        }
        HidD_GetHidGuid(out var hidGuid);
        if (CM_Get_Device_Interface_List_SizeW(out uint count, ref hidGuid, null, 0) != 0 || count <= 1)
        {
            RetainNotifications([]);
            return Finish();
        }

        var paths = new char[count];
        if (CM_Get_Device_Interface_ListW(ref hidGuid, null, paths, count, 0) != 0)
            return Finish();

        var scan = new ReceiverInventory(devices);
        var candidates = scan.Candidates;
        var inputIds = new HashSet<string?>(candidates.Keys.Select(UsbProfiles.HardwareId));
        foreach (string path in new string(paths).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var code = UsbProfiles.Identify(path);
            var id = code ?? UsbProfiles.HardwareId(path);
            bool g2 = id is "35BB:A209" or "35BB:A009";
            bool shared = id is "0E6A:0110" or "1915:1025" or "B6A4:4001" or "1A2C:7FFF" or "1A2C:8FFF" or "391D:1A37" or "25A7:FA70" or "2B89:0043" or "3837:3033" or "5253:1021";
            if (id == null || code == null && !usbOnly && !g2 && !shared && !inputIds.Contains(id) && !compositeIds.Contains(id)) continue;
            using var inspect = CreateFileW(path, 0, 3, 0, 3, 0, 0);
            if (inspect.IsInvalid || !TryCaps(inspect, out var caps))
            {
                diagnostic($"{id}  无法读取接口信息 / unavailable");
                continue;
            }
            diagnostic($"{id}  {caps.UsagePage:X4}:{caps.Usage:X4}  " +
                $"{caps.InputLength}/{caps.OutputLength}/{caps.FeatureLength}" + InterfaceTag(path) +
                (code == null && !shared && !g2
                    ? "  无电量协议 / no battery profile" : ""));
            if (code == null && !g2 && !shared && !inputIds.Contains(id)) continue;
            string? parent = UsbParent(path);
            if (code == null)
            {
                var port = new HidPort(path,caps.UsagePage,caps.Usage,caps.InputLength,caps.OutputLength,caps.FeatureLength);
                if (g2 && UsbProfiles.G2Receiver(id,port) is { } receiver)
                {
                    devices.Add(receiver);
                    if (parent != null) candidates["usb:" + parent] = receiver;
                }
                if (parent == null) continue;
                if (id == "35BB:A009") scan.Shared.Add((id,parent,port));
                if (shared) scan.Shared.Add((id,parent,port with { Product = ProductName(inspect) }));
                foreach (int type in BatterySources(inspect,port)) scan.Standard.Add((id,parent,port,type));
                continue;
            }
            // Keep the connection-only fallback if the mouse collection cannot
            // be tied to one physical receiver. Never merge two by model alone.
            if (parent == null && (UsbProfiles.RazerModel(code) != null || code is "24AE:1462" or "7768:642C" or "20BC:5174" or "3554:FA09" or "41E4:2201" or "258A:0138" or "0B05:1ACE"
                or "2717:50A8" or "2717:50A9" or "258A:010C" or "32C2:0018" or "3554:FB35" or "3554:FB36"
                or "249A:5C2F" or "248D:5B5F" or "A8A5:2255" or "1395:0303" or "1395:0101" or "1D57:FA65"
                or "05AC:024F" or "0C45:FEFE" or "088D:052F" or "32C2:0027" or "1EA7:0066"))
            {
                diagnostic($"{id}  接口不匹配或不唯一 / skipped");
                continue;
            }
            string model = ProductName(inspect);
            var collection = new HidPort(path,caps.UsagePage,caps.Usage,caps.InputLength,caps.OutputLength,caps.FeatureLength,model);
            if (code == "0C45:FEFE" && model == "2.4G Dongle" && collection.Is(0xff60,0x61) && collection.Interface(3))
                collection = collection with { RadioRevision = SonixRevision(inspect) };
            if (code == "3554:FA09" && model == "2.4" && collection.Is(0xff02,2))
                collection = collection with { B98Receiver = IsB98(inspect) };
            if (code is "2717:50A8" or "2717:50A9" or "258A:010C" or "0C45:FEFE" or "1EA7:0066")
                foreach (int source in BatterySources(inspect,collection))
                    scan.Standard.Add((code,parent!,collection,source));
            scan.Ports.Add((code, parent ?? path, collection));
        }

        Guid UsbOnlyContainer(string parent)
        {
            var id = ReceiverContainer(parent);
            return bluetooth.HasContainer(id) ? Guid.Empty : id;
        }
        await ReadReceivers(scan,PollBounded,UsbOnlyContainer,ReadContainerBattery,diagnostic,ReadHidBattery);
        return Finish();
    }

    // Keep the collection layout and parent links intact across detection,
    // protocol selection and the final merge. Replays substitute only I/O.
    internal sealed class ReceiverInventory(List<BatteryDevice> devices)
    {
        internal readonly List<BatteryDevice> Devices = devices;
        internal readonly List<(string Code,string Parent,HidPort Port)> Ports = [];
        internal readonly List<(string Code,string Parent,HidPort Port)> Shared = [];
        internal readonly List<(string Code,string Parent,HidPort Port,int Type)> Standard = [];
        internal readonly Dictionary<string,BatteryDevice> Candidates = devices
            .Where(d => d.Connection is Connection.Usb or Connection.Wired || d.Name == "AULA F99")
            .ToDictionary(d => d.Id,StringComparer.OrdinalIgnoreCase);
    }

    internal static async Task ReadReceivers(ReceiverInventory scan,Func<UsbTarget,Task<PollResult>> poll,
        Func<string,Guid> container,Func<string,Guid,Task<int?>> readWindows,Action<string> diagnostic,
        Func<HidPort,HidBattery?>? readHid = null)
    {
        var devices = scan.Devices;
        var candidates = scan.Candidates;
        var standard = scan.Standard;
        var sharedPorts = scan.Shared;
        var ports = scan.Ports;
        var targets = new List<UsbTarget>();
        var fallbacks = new Dictionary<UsbTarget,UsbTarget>();
        var windowsSources = new List<ReceiverSource>();
        foreach (var group in sharedPorts.GroupBy(x => x.Parent, StringComparer.OrdinalIgnoreCase))
        {
            string id = "usb:" + group.Key;
            if (group.First().Code == "35BB:A009")
            {
                // The 7.1 and G2 S share this layout. Keep the original HID
                // identity and standard field priority. Never use A209 BLE commands.
                var audio = group.Select(x => x.Port).ToArray();
                if (audio.Length == 3 && audio.All(p => p.Interface(3) && UsbProfiles.HardwareId(p.Path) == "35BB:A009") &&
                    audio.Count(p => p.Is(12,1) && p.Input == 3 && p.Output == 0 && p.Feature == 0) == 1 &&
                    audio.Count(p => p.Is(12,1) && p.Duplex(2) && p.Feature == 16) == 1 &&
                    candidates.TryGetValue(id,out var dongle) && dongle.Connection == Connection.Dongle &&
                    audio.Any(p => UsbProfiles.G2Receiver("35BB:A009",p) == dongle))
                {
                    int position = devices.IndexOf(dongle);
                    if (position < 0) continue;
                    var matched = dongle with {Connection=Connection.Receiver, ShowReceiver=true};
                    devices[position] = candidates[id] = matched;
                    windowsSources.Add(new(group.Key,matched.Id,matched.Kind,audio));
                }
                continue;
            }
            if (group.First().Code is not ("1A2C:7FFF" or "391D:1A37" or "2B89:0043" or "25A7:FA70" or "3837:3033" or "5253:1021") &&
                devices.Any(d => d.Id.Equals(id,StringComparison.OrdinalIgnoreCase))) continue;
            var collections = group.Select(x => x.Port).ToArray();
            var device = UsbProfiles.SharedInput(group.First().Code, id, collections);
            if (device == null || group.First().Code is "2B89:0043" or "5253:1021" &&
                candidates.TryGetValue(id,out var prior) && prior.Kind == DeviceKind.Keyboard)
            {
                diagnostic($"{group.First().Code}  接口不匹配或不唯一 / skipped");
                continue;
            }
            RemoveInputFallback(devices,group.Key);
            devices.Add(device);
            candidates[id] = device;
            if (group.First().Code is "1A2C:7FFF" or "1A2C:8FFF" or "25A7:FA70" or "2B89:0043" or "0E6A:0110")
                windowsSources.Add(new(group.Key,device.Id,device.Kind,collections));
            if (device.Kind==DeviceKind.SharedReceiver)
            {
                var port=collections.Single(p=>p.Interface(0) && p.Is(0xff02,2));
                var passive=new UsbTarget("1A2C:8FFF",new(BatteryProtocol.Semico,"",device.Kind),port,InputId:id);
                targets.Add(passive);
                if (StandardTarget(passive.Code,device,standard.Where(s=>s.Parent.Equals(group.Key,StringComparison.OrdinalIgnoreCase))
                    .Select(s=>(s.Port,s.Type))) is { } standardInput) fallbacks[passive]=standardInput;
            }
        }
        // A descriptor can advertise a battery value that never answers.
        // Keep the validated vendor path as a fallback on that same parent.
        foreach (var group in standard.Where(x => x.Code is not ("0C45:FEFE" or "1EA7:0066") &&
            !(x.Code=="1A2C:8FFF" && candidates.TryGetValue("usb:"+x.Parent,out var shared) && shared.Kind==DeviceKind.SharedReceiver))
            .GroupBy(x => x.Parent, StringComparer.OrdinalIgnoreCase))
        {
            if (!candidates.TryGetValue("usb:" + group.Key,out var input)) continue;
            var fields = group.Select(x => (x.Port,x.Type)).ToArray();
            string code = group.First().Code;
            if (StandardTarget(code,input,fields) is not { } target) continue;
            targets.Add(target);
            // A separate input snapshot can remain readable when the Feature
            // request fails. Only use a field declared as battery by Windows,
            // never the fixed vendor status bytes of report 06.
            if (code == "25A7:FA70" && !target.StandardInput &&
                input is {Kind:DeviceKind.Keyboard,Connection:Connection.Receiver} &&
                windowsSources.FirstOrDefault(s => s.Id == input.Id)?.Ports is { } layout &&
                layout.Any(p => p.Is(0xff02,2) && p.Path == target.Port.Path) &&
                StandardTarget(code,input,fields.Where(x => x.Type == InputReport)) is { } snapshot &&
                layout.Any(p => p.Is(0xff01,0) && p.Path == snapshot.Port.Path))
                fallbacks[target] = snapshot;
            // The 7.1 receiver has a two-byte input and a 16-byte feature
            // on the same consumer collection. Require separate battery caps.
            if (code == "35BB:A009" && input.Connection == Connection.Receiver && !target.StandardInput &&
                target.Port.Is(12,1) && target.Port.Feature == 16 && target.Port.Duplex(2) &&
                StandardTarget(code,input,fields.Where(x => x.Type == InputReport)) is { } audioSnapshot &&
                audioSnapshot.Port.Path == target.Port.Path)
                fallbacks[target] = audioSnapshot;
        }
        foreach (var group in sharedPorts.Where(x => x.Code is "391D:1A37" or "3837:3033" or "5253:1021")
            .GroupBy(x => x.Parent,StringComparer.OrdinalIgnoreCase))
        {
            string id = "usb:" + group.Key;
            if (!candidates.TryGetValue(id,out var device)) continue;
            var collections = group.Select(x => x.Port).ToArray();
            var vendor = (group.First().Code,device.Kind) switch
            {
                ("391D:1A37",DeviceKind.Mouse) => DragonflyTarget(device,collections),
                ("3837:3033",DeviceKind.Keyboard) => UsbProfiles.GlwTarget(device,collections),
                ("5253:1021",DeviceKind.Mouse) when device.Name=="MCHOSE A7 Pro" &&
                    UsbProfiles.SharedInput("5253:1021",id,collections)==device =>
                    new UsbTarget("5253:1021",new(BatteryProtocol.MchoseA7Pro,device.Name),
                        collections.Single(UsbProfiles.A7Control),InputId:id),
                _ => null
            };
            if (vendor == null) continue;
            var primary = targets.FirstOrDefault(t => t.Profile.Protocol == BatteryProtocol.StandardHid &&
                string.Equals(t.InputId,id,StringComparison.OrdinalIgnoreCase));
            if (primary == null) targets.Add(vendor);
            else fallbacks[primary] = vendor;
        }
        foreach (var group in ports.GroupBy(x => x.Parent, StringComparer.OrdinalIgnoreCase))
        {
            var collections = group.Select(x => x.Port).ToArray();
            if (group.First().Code == "1EA7:0066")
            {
                string id = "usb:" + group.Key;
                var keys = devices.FirstOrDefault(d => d.Id.Equals(id,StringComparison.OrdinalIgnoreCase) &&
                    d.Kind == DeviceKind.Keyboard);
                if (keys != null || collections.Any(p => InputIdentity.NamedKind(p.Product)==DeviceKind.Keyboard))
                {
                    // A conflicting sibling must not donate a mouse level to a keyboard.
                    if (collections.Any(p => p.Is(1,6)) &&
                        !collections.Any(p => InputIdentity.NamedKind(p.Product)==DeviceKind.Mouse))
                    {
                        if (keys == null)
                        {
                            var model = collections.Any(p => InputIdentity.WirelessKeyboard(p.Product)=="aigo N18max")
                                ? "aigo N18max" : "";
                            keys = new(id,model,DeviceKind.Keyboard,null,Connection.Receiver,ShowReceiver:true);
                            devices.Add(keys);
                        }
                        windowsSources.Add(new(group.Key,keys.Id,keys.Kind,collections));
                        var fields = standard.Where(x => x.Parent.Equals(group.Key,StringComparison.OrdinalIgnoreCase) &&
                            x.Port.Is(1,6)).Select(x => (x.Port,x.Type));
                        if (StandardTarget("1EA7:0066",keys,fields) is { } field) targets.Add(field);
                    }
                    else diagnostic("1EA7:0066  接口不匹配或不唯一 / skipped");
                    continue;
                }
            }
            if (targets.Any(t => t.Profile.Protocol == BatteryProtocol.StandardHid &&
                string.Equals(t.InputId,"usb:" + group.Key,StringComparison.OrdinalIgnoreCase))) continue;
            var target = UsbProfiles.Match(group.First().Code, collections);
            if (target is {Code:"24AE:1462",Profile.Protocol:BatteryProtocol.Rapoo})
                windowsSources.Add(new(group.Key,target.Port.Path,DeviceKind.Mouse,collections));
            if (target is {Code:"1EA7:0066",Profile.Protocol:BatteryProtocol.Hs6209} &&
                collections.Any(p => p.Is(1,2)))
            {
                var mouse = target.Reading(null);
                var fields = standard.Where(x => x.Parent.Equals(group.Key,StringComparison.OrdinalIgnoreCase) &&
                    (x.Port.Path == target.Port.Path || x.Port.Is(1,2))).Select(x => (x.Port,x.Type));
                if (StandardTarget(target.Code,mouse,fields) is { } primary)
                {
                    devices.Add(mouse);
                    targets.Add(primary);
                    fallbacks[primary] = target with { InputId=mouse.Id };
                    continue;
                }
            }
            if (target?.Code == "0C45:FEFE" && target.Profile.Kind == DeviceKind.Keyboard)
            {
                var receiver = target.Reading(null);
                windowsSources.Add(new(group.Key,receiver.Id,receiver.Kind,collections));
                // Keep working vendor reads. Some firmware may also expose a
                // discrete HID battery value on another collection.
                var fields = standard.Where(x => x.Parent.Equals(group.Key,StringComparison.OrdinalIgnoreCase))
                    .Select(x => (x.Port,x.Type));
                if (StandardTarget(target.Code,receiver,fields) is { } battery) fallbacks[target] = battery;
            }
            if (group.First().Code == "32C2:0018" && UsbProfiles.HasKeyboardReceiver(collections))
            {
                string name = collections.Any(p => InputIdentity.WirelessKeyboard(p.Product) == "Acer OKR232")
                    ? "Acer OKR232" : "";
                devices.Add(new("keyboard:" + group.Key, name, DeviceKind.Keyboard, null, Connection.Dongle));
            }
            if (target == null)
            {
                var detected = UsbProfiles.KeyboardReceiver(group.First().Code, collections) ??
                    UsbProfiles.FixedHeadset(group.First().Code, collections);
                if (detected != null && !devices.Any(d => d.Id.Equals("usb:" + group.Key,StringComparison.OrdinalIgnoreCase)))
                    devices.Add(detected);
                diagnostic($"{group.First().Code}  接口不匹配或不唯一 / skipped");
                continue;
            }
            if (target.Profile.Protocol == BatteryProtocol.BetopKp70C)
            {
                var slot = Gamepads.ReceiverSlot(devices,ports.Count(p => p.Code == target.Code && p.Port.Is(0xff,3)));
                if (slot == null) continue;
                target = target with {InputId=slot};
            }
            else if (target.Profile.Protocol is BatteryProtocol.LeobogGm3 or BatteryProtocol.Mk71 or BatteryProtocol.AulaWired)
                target = target with { InputId = "usb:" + group.Key };
            else
                RemoveInputFallback(devices, group.Key);
            targets.Add(target);
        }
        RetainNotifications(targets);
        static string Describe(UsbTarget target,PollResult sample)
        {
            var values = sample.Values.Where(d => d.Percent.HasValue && d.Age == ReadingAge.Current)
                .Select(d => $"{d.Kind} {d.Percent}%");
            var result = string.Join(", ", values.DefaultIfEmpty(sample.Deferred ? "读取中 / pending" : "无有效读数 / no valid reply"));
            return $"{target.Code}  {target.Profile.Protocol}  {result}  {sample.Evidence.Summary}";
        }
        async Task<(UsbTarget Target,PollResult Sample,string First,string? Second)> ReadOne(UsbTarget target)
        {
            var first = await poll(target);
            string summary = Describe(target,first);
            if (first.Deferred || !fallbacks.TryGetValue(target,out var fallback) || first.Values.Any(d => d.HasReading))
                return (target,first,summary,null);
            var extra = await poll(fallback);
            string second = Describe(fallback,extra);
            return extra.Values.Length == 0 ? (target,first,summary,second) : (fallback,extra,summary,second);
        }
        var readings = await Task.WhenAll(targets.Select(ReadOne));
        foreach (var (target,sample,first,second) in readings)
        {
            var result = sample.Values;
            // A busy handle or a cooldown isn't a failed measurement. Let
            // history age normally instead of replacing it via another source.
            if (sample.Deferred)
                windowsSources.RemoveAll(s => s.Id.Equals(target.InputId ?? target.Port.Path,StringComparison.OrdinalIgnoreCase));
            diagnostic(first);
            if (second != null) diagnostic(second);
            if (target.InputId != null && result.Length != 0)
                devices.RemoveAll(d => d.Id.Equals(target.InputId, StringComparison.OrdinalIgnoreCase));
            devices.AddRange(result);
            if (sample.Deferred && sample.Evidence.Issue==ProbeIssue.Cooldown)
                for (int i=0;i<devices.Count;i++)
                    if (!devices[i].HasReading && devices[i].Id.Equals(target.InputId ?? target.Port.Path,StringComparison.OrdinalIgnoreCase))
                        devices[i]=devices[i] with {PollSkipped=true};
        }
        await FillReceiverLevels(devices,windowsSources,container,readWindows,diagnostic,readHid);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct HidAttributes
    {
        public int Size;
        public ushort Vendor, Product, Version;
    }
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetAttributes(SafeFileHandle handle, ref HidAttributes attributes);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetManufacturerString(SafeFileHandle handle, [Out] byte[] buffer, int size);

    static ushort SonixRevision(SafeFileHandle handle)
    {
        var info = new HidAttributes {Size=Marshal.SizeOf<HidAttributes>()};
        return HidD_GetAttributes(handle,ref info) && info.Vendor == 0x0c45 && info.Product == 0xfefe
            ? info.Version : (ushort)0;
    }

    static bool IsB98(SafeFileHandle handle)
    {
        var info = new HidAttributes {Size=Marshal.SizeOf<HidAttributes>()};
        byte[] bytes = new byte[256];
        return HidD_GetAttributes(handle,ref info) && info.Vendor == 0x3554 &&
            info.Product == 0xfa09 && info.Version == 0x3001 &&
            HidD_GetManufacturerString(handle,bytes,bytes.Length) &&
            System.Text.Encoding.Unicode.GetString(bytes).TrimEnd('\0').Trim() == "SIN";
    }

    static string ProductName(SafeFileHandle handle)
    {
        byte[] bytes = new byte[256];
        return HidD_GetProductString(handle, bytes, bytes.Length)
            ? System.Text.Encoding.Unicode.GetString(bytes).TrimEnd('\0').Trim() : "";
    }

    internal static void RemoveInputFallback(List<BatteryDevice> devices, string parent) =>
        devices.RemoveAll(d => d.Id.Equals("usb:" + parent, StringComparison.OrdinalIgnoreCase));

    private static string? UsbParent(string path) => UsbParent(path,out _);

    private static string? UsbParent(string path,out uint child)
    {
        child = 0;
        // Resolve the device instance property, not the collection suffix (Col01 etc.).
        var instance = new PropertyKey(new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), 256);
        var bytes = new byte[1024];
        uint size = (uint)bytes.Length;
        if (CM_Get_Device_Interface_PropertyW(path, ref instance, out uint type, bytes, ref size, 0) != 0 ||
            type != 18 || size > bytes.Length) return null;
        var id = System.Text.Encoding.Unicode.GetString(bytes, 0, (int)size).TrimEnd('\0');
        if (CM_Locate_DevNodeW(out var node, id, 0) != 0) return null;
        child = node;
        for (int i = 0; i < 6 && CM_Get_Parent(out var parent, node, 0) == 0; i++)
        {
            node = parent;
            if (!CM_Get_Device_IDW(node, out id)) break;
            if (id.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase) &&
                id.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) < 0)
                return UsbProfiles.HardwareId(path) == UsbProfiles.HardwareId(id) ? id : null;
        }
        return null;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_Interface_PropertyW(string path, ref PropertyKey key, out uint type,
        [Out] byte[] buffer, ref uint length, uint flags);

    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetProductString(SafeFileHandle handle, [Out] byte[] buffer, int size);

    private static bool TryCaps(SafeFileHandle handle, out HidCaps caps)
    {
        caps = default;
        if (!HidD_GetPreparsedData(handle, out nint data))
            return false;
        try { return HidP_GetCaps(data, out caps) == 0x110000; }
        finally { HidD_FreePreparsedData(data); }
    }

    private static readonly Guid SystemContainer = new("00000000-0000-0000-ffff-ffffffffffff");
    private static readonly PropertyKey Service = new(ClassKey.Format, 6);
    private static readonly PropertyKey HardwareIds = new(ClassKey.Format, 3);
    private static readonly PropertyKey CompatibleIds = new(ClassKey.Format, 4);

    [DllImport("powrprof.dll", ExactSpelling = true)]
    private static extern int PowerDeterminePlatformRole();

    private static Guid Container(uint node)
    {
        var bytes = new byte[16];
        return ReadProperty(node, ContainerId, 13, bytes, out var size) && size == 16 ? new Guid(bytes) : Guid.Empty;
    }

    private static bool OtherInput(uint node)
    {
        // A touchpad or game controller can expose an extra legacy mouse collection.
        var data = new byte[2048];
        foreach (var key in new[] { HardwareIds, CompatibleIds })
        {
            if (!ReadProperty(node, key, 0x2012, data, out var count) || count > data.Length) continue;
            var ids = System.Text.Encoding.Unicode.GetString(data, 0, (int)count);
            if (ids.Split('\0').Any(InputIdentity.OtherUsage)) return true;
        }
        return false;
    }

    private static List<BatteryDevice> ReadInputs(Action<string> diagnostic, bool usbOnly, HashSet<string> compositeIds, BluetoothReadings readings)
    {
        bool mobile = PowerDeterminePlatformRole() == 2; // PlatformRoleMobile
        var inputs = new Dictionary<string, PhysicalInput>(StringComparer.OrdinalIgnoreCase);
        // Legacy PS/2 keyboards are ACPI keyboard-class nodes, outside the HID enumerator.
        var ids = DeviceIds("HID").AsEnumerable();
        if (mobile)
            ids = ids.Concat(DeviceIds(KeyboardClass.ToString("B"), 0x300) // FILTER_CLASS | PRESENT
                .Where(id => id.StartsWith(@"ACPI\", StringComparison.OrdinalIgnoreCase)));
        foreach (string id in ids)
        {
            if (CM_Locate_DevNodeW(out uint node, id, 0) != 0) continue;
            byte[] deviceClass = new byte[16];
            if (!ReadProperty(node, ClassKey, 13, deviceClass, out uint size) || size != 16) continue;
            var classId = new Guid(deviceClass);
            var function = classId == MouseClass ? InputFunctions.Mouse :
                classId == KeyboardClass ? InputFunctions.Keyboard :
                OtherInput(node) ? InputFunctions.Other : InputFunctions.None;
            if (function == InputFunctions.None) continue;

            bool bluetooth = false;
            string? usbInterfaceCode = null;
            string product = ReadString(node, BusName) ?? "";
            for (int depth = 0; depth < 12; depth++)
            {
                if (!CM_Get_Device_IDW(node, out var nodeId)) break;
                bluetooth |= IsBluetooth(nodeId);
                if (!bluetooth && nodeId.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase))
                {
                    // A missing composite parent must not merge unrelated devices at the hub.
                    var nodeCode = UsbProfiles.HardwareId(nodeId);
                    if (nodeCode == null || (usbInterfaceCode != null && nodeCode != usbInterfaceCode)) break;
                    usbInterfaceCode = nodeCode;
                    string reported = ReadString(node, BusName) ?? "";
                    if (nodeId.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        Record(nodeId, reported, Container(node) == SystemContainer);
                        break;
                    }
                    if (InputIdentity.Model(reported).Length != 0) product = reported;
                }
                if (!bluetooth && usbInterfaceCode == null && nodeId.StartsWith(@"ACPI\", StringComparison.OrdinalIgnoreCase))
                {
                    if (mobile && InputIdentity.InternalTransport(ReadString(node, Service), depth == 0))
                        Record(nodeId, "", true);
                    break;
                }
                if (IsBluetooth(nodeId) && !usbOnly && IsConnected(node))
                    ObserveBluetooth(readings, node, nodeId, function == InputFunctions.Mouse ? DeviceKind.Mouse :
                        function == InputFunctions.Keyboard ? DeviceKind.Keyboard : null);
                if (CM_Get_Parent(out uint parent, node, 0) != 0) break;
                node = parent;
            }

            void Record(string parentId, string parentName, bool systemPort)
            {
                if (!inputs.TryGetValue(parentId, out var input))
                    inputs.Add(parentId, input = new PhysicalInput(parentId));
                input.Observe(function, parentName, product, systemPort);
            }
        }

        var result = new List<BatteryDevice>();
        if (!usbOnly)
        {
            // BLE battery service nodes can be siblings of the input service.
            foreach (string id in DeviceIds("BTHLE").Concat(DeviceIds("BTHENUM")).Concat(DeviceIds("BTHLEDEVICE")))
                if (CM_Locate_DevNodeW(out uint node, id, 0) == 0 && IsConnected(node))
                    ObserveBluetooth(readings, node, id, null);
            HeadsetReader.AddConnected(result);
            readings.Apply(result);
        }
        foreach (var pair in inputs)
        {
            var device = pair.Value.Resolve(mobile);
            if (device != null && !result.Any(d => d.Id.Equals(device.Id, StringComparison.OrdinalIgnoreCase)))
                result.Add(device);

            string tag = UsbProfiles.HardwareId(pair.Key) ?? "ACPI";
            // Include only interface metadata for skipped composite inputs. They
            // never enter the standard battery candidate list or receive queries.
            if (tag != "ACPI" && pair.Value.Functions == (InputFunctions.Mouse | InputFunctions.Keyboard))
                compositeIds.Add(tag);
            string decision = device != null ? $"{device.Kind} / {device.Connection}" :
                UsbProfiles.Identify(pair.Key) != null ? "另查协议 / protocol" : "跳过 / skipped";
            diagnostic($"输入 / Input {tag}  {pair.Value.Functions} -> {decision}");
        }
        return result;
    }

    private static void ObserveBluetooth(BluetoothReadings readings, uint node, string id, DeviceKind? input)
    {
        byte[] level = new byte[1];
        int? percent = ReadProperty(node, BluetoothBattery, 3, level, out uint size) && size == 1
            ? level[0] : null;
        byte[] categories = new byte[512];
        DeviceKind? category = null;
        if (ReadProperty(node, BluetoothCategory, 0x2012, categories, out uint length))
        {
            string[] names = System.Text.Encoding.Unicode.GetString(categories, 0, (int)length).Split('\0');
            bool mouse = names.Contains("Input.Mouse"), keyboard = names.Contains("Input.Keyboard");
            if (mouse != keyboard) category = mouse ? DeviceKind.Mouse : DeviceKind.Keyboard;
        }
        string name = InputIdentity.Model(ReadString(node, FriendlyName) ??
            (id.StartsWith(@"BTHLEDEVICE\", StringComparison.OrdinalIgnoreCase) ? "" : ReadString(node, Description)));
        readings.Observe(BluetoothId(node, id), id, category ?? input, name, percent, category.HasValue,
            percent is >= 0 and <= 100 ? null : NodeLevel(node));
    }

    private static string[] DeviceIds(string enumerator, uint flags = 0x101)
    {
        if (CM_Get_Device_ID_List_SizeW(out uint length, enumerator, flags) != 0)
            return [];
        var ids = new char[length];
        return CM_Get_Device_ID_ListW(enumerator, ids, length, flags) == 0
            ? new string(ids).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)
            : [];
    }

    private static bool IsConnected(uint node) =>
        CM_Get_DevNode_Status(out uint status, out _, node, 0) == 0 && (status & 0x02000000) == 0;

    // Some Battery Service nodes have no container of their own. Join only the
    // standard 180F service to its actual BLE parent, never by friendly name.
    private static readonly System.Text.RegularExpressions.Regex BatteryServiceNode = new(
        @"\ABTHLEDEVICE\\\{0000180F-0000-1000-8000-00805F9B34FB\}_DEV_(?:VID&[0-9A-F]{6}_PID&[0-9A-F]{4}_REV&[0-9A-F]{4}_)?([0-9A-F]{12})\\[^\\]+\z",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    internal static string BluetoothKey(string nodeId, Guid container,
        Func<(string Id,Guid Container)?> parent)
    {
        if (container != Guid.Empty && container != SystemContainer) return $"bluetooth:{container}";
        var service = BatteryServiceNode.Match(nodeId);
        if (!service.Success || service.Groups[1].Value == "000000000000" ||
            parent() is not { } device || device.Container == SystemContainer ||
            !device.Id.StartsWith(@"BTHLE\DEV_" + service.Groups[1].Value + "\\",StringComparison.OrdinalIgnoreCase))
            return nodeId;
        return device.Container == Guid.Empty ? device.Id : $"bluetooth:{device.Container}";
    }

    private static string BluetoothId(uint node, string fallback) =>
        BluetoothKey(fallback,Container(node),() =>
        {
            if (CM_Get_Parent(out var parent,node,0) != 0 || !IsConnected(parent) ||
                !CM_Get_Device_IDW(parent,out var id)) return null;
            Guid container = Container(parent);
            if (CM_Get_Parent(out var current,node,0) != 0 || current != parent ||
                !CM_Get_Device_IDW(node,out var after) || !after.Equals(fallback,StringComparison.OrdinalIgnoreCase))
                return null;
            return (id,container);
        });

    private static bool IsBluetooth(string id) =>
        id.StartsWith("BTHLE\\", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith("BTHLEDEVICE\\", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith("BTHENUM\\", StringComparison.OrdinalIgnoreCase);

    private static bool CM_Get_Device_IDW(uint node, out string id)
    {
        var buffer = new char[256];
        bool found = CM_Get_Device_IDW(node, buffer, (uint)buffer.Length, 0) == 0;
        id = found ? new string(buffer).TrimEnd('\0') : "";
        return found;
    }

    private static string? ReadString(uint node, PropertyKey key)
    {
        var bytes = new byte[512];
        return ReadProperty(node, key, 18, bytes, out uint size)
            ? System.Text.Encoding.Unicode.GetString(bytes, 0, (int)size).TrimEnd('\0')
            : null;
    }

    private static bool ReadProperty(uint node, PropertyKey key, uint expectedType, byte[] buffer, out uint size)
    {
        size = (uint)buffer.Length;
        return CM_Get_DevNode_PropertyW(node, ref key, out uint type, buffer, ref size, 0) == 0 &&
            type == expectedType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(Guid format, uint id)
    {
        public readonly Guid Format = format;
        public readonly uint Id = id;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct HidCaps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort UsagePage;
        [FieldOffset(4)] public ushort InputLength;
        [FieldOffset(6)] public ushort OutputLength;
        [FieldOffset(8)] public ushort FeatureLength;
        [FieldOffset(46)] public ushort InputButtons;
        [FieldOffset(48)] public ushort InputValues;
        [FieldOffset(52)] public ushort OutputButtons;
        [FieldOffset(54)] public ushort OutputValues;
        [FieldOffset(58)] public ushort FeatureButtons;
        [FieldOffset(60)] public ushort FeatureValues;
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out nint data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(nint data, out HidCaps caps);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_Interface_List_SizeW(out uint size, ref Guid guid, string? device, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_Interface_ListW(ref Guid guid, string? device, [Out] char[] paths, uint size, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] ids, uint size, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_IDW(uint node, [Out] char[] id, uint length, uint flags);
    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_PropertyW(uint node, ref PropertyKey key, out uint type,
        [Out] byte[] buffer, ref uint length, uint flags);
}
