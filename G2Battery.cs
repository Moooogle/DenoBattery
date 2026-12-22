#if NETFRAMEWORK
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;
#endif

namespace DenoBattery;

// The G2 wireless receiver carries audio. Its separate BLE control service
// supplies battery notifications. Never send these bytes to a USB collection.
static class G2Battery
{
    internal static byte[] Query() => [0xaa,0xec,0xd0,0,0,0x66];

    // A notification may contain a prefix or several complete frames.
    internal static int? Parse(byte[] b)
    {
        for (int i = 0; i + 7 <= b.Length; ++i)
        {
            if (b[i] is not (0xbb or 0xcc) || b[i+1] != 0xec || b[i+2] != 0xd0) continue;
            int length = (b[i+3] << 8) | b[i+4];
            int end = i + 5 + length;
            if (length == 0 || end >= b.Length || b[i+5] > 100) continue;
            int sum = 0;
            for (int j = i; j < end; ++j) sum += b[j];
            if ((sum & 255) == b[end]) return b[i+5];
        }
        return null;
    }

    // MI_00 is the present USB audio function, independent of HID access.
    // Use it only for identification. Never open it or send USB commands.
    internal static void AddAudioFallback(List<BatteryDevice> devices, IEnumerable<string> usb)
    {
        const string prefix = @"USB\VID_35BB&PID_A209&MI_00\";
        var audio = usb.Where(id => id.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
            id.Length > prefix.Length).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (audio.Length == 1 && devices.Any(Eligible)) return;
        if (audio.Length > 1) devices.RemoveAll(Eligible);
        foreach (string id in audio)
            devices.Add(new(id,"HECATE G2",DeviceKind.Earbuds,null,Connection.Dongle));
    }

    internal static bool Eligible(BatteryDevice device) =>
        device.Kind == DeviceKind.Earbuds && device.Name == "HECATE G2" &&
        device.Connection == Connection.Dongle && UsbProfiles.HardwareId(device.Id) == "35BB:A209";

    // Name and service can arrive in separate packets. Don't pick the
    // strongest signal if more than one compatible accessory is nearby.
    internal sealed class Discovery
    {
        private readonly HashSet<ulong> names = [];
        private readonly HashSet<ulong> services = [];
        public void Observe(ulong address, string name, bool service)
        {
            if (address == 0) return;
            lock (names)
            {
                if (name.Equals("EDIFIER BLE",StringComparison.OrdinalIgnoreCase)) names.Add(address);
                if (service) services.Add(address);
            }
        }
        public ulong? Single()
        {
            lock (names)
                return names.Count == 1 && services.SetEquals(names) ? names.Single() : null;
        }
    }

    static readonly object Gate = new();
    static Task<int?>? pending;
    static string? receiver;
    static long next;
    static CancellationTokenSource? stop;

    internal static void Refresh(List<BatteryDevice> devices, Action<string> diagnostic)
    {
        if (!DesktopRuntime.IsWindows) return;
        lock (Gate)
        {
            var candidates = devices.Where(Eligible).ToArray();
            var current = candidates.Length == 1 && !devices.Any(d => d.Kind == DeviceKind.Earbuds &&
                d.Connection == Connection.Device && d.Percent.HasValue && InputIdentity.IsG2(d.Name))
                ? candidates[0] : null;
            if (receiver != current?.Id)
            {
                stop?.Cancel();
                stop?.Dispose();
                stop = null;
                pending = null;
                next = 0;
                receiver = current?.Id;
            }
            if (current == null) return;
            long now = DesktopRuntime.Milliseconds;
            int? level = null;
            if (pending?.IsCompleted == true)
            {
                if (pending.Status == TaskStatus.RanToCompletion && stop?.IsCancellationRequested == false &&
                    now <= next + 15_000) // discard a result left pending across a long system sleep
                    level = pending.Result;
                pending = null;
                stop?.Dispose();
                stop = null;
            }
            if (pending == null && now >= next)
            {
                next = now + 30_000;
                stop = new CancellationTokenSource();
                var token = stop.Token;
                pending = Task.Run(async () =>
                {
                    try
                    {
#if NETFRAMEWORK
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(20000);
                        return await Read(timeout.Token);
#else
                        await Task.CompletedTask;
                        return (int?)null;
#endif
                    }
                    catch (Exception) { return (int?)null; } // unavailable radio, access denied, timeout
                });
            }
            devices[devices.IndexOf(current)] = current with
                { Connection = Connection.Receiver, Percent = level, ShowReceiver = !level.HasValue };
            diagnostic("35BB:A209  G2Ble  " + (level.HasValue ? $"Earbuds {level}%" :
                pending != null ? "读取中 / pending" : "无有效读数 / no valid reply"));
        }
    }

#if NETFRAMEWORK
    static readonly Guid Advertised = new("0000f700-0000-1000-8000-00805f9b34fb");
    static readonly Guid Service = new("4809f701-1a48-11e9-ab14-d663bd873d93");
    static readonly Guid Rx = new("48090001-1a48-11e9-ab14-d663bd873d93");
    static readonly Guid Tx = new("48090002-1a48-11e9-ab14-d663bd873d93");

    internal static async Task<T> Complete<T>(IAsyncOperation<T> operation, CancellationToken token)
    {
        var ready = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed = (op, state) =>
        {
            try { ready.TrySetResult(op.GetResults()); }
            catch (Exception error) { ready.TrySetException(error); }
        };
        using var cancel = token.Register(() =>
        {
            ready.TrySetCanceled();
            try { operation.Cancel(); } catch (Exception) { }
        });
        return await ready.Task;
    }

    static async Task<int?> Read(CancellationToken token)
    {
        var discovery = new Discovery();
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        void Heard(BluetoothLEAdvertisementWatcher _, BluetoothLEAdvertisementReceivedEventArgs args)
        {
            try { discovery.Observe(args.BluetoothAddress,args.Advertisement.LocalName,
                args.Advertisement.ServiceUuids.Contains(Advertised)); }
            catch (Exception) { } // radio was removed
        }
        watcher.Received += Heard;
        try { watcher.Start(); await Task.Delay(8000,token); }
        finally { watcher.Received -= Heard; watcher.Stop(); }
        if (discovery.Single() is not ulong address) return null;
        using var device = await Complete(BluetoothLEDevice.FromBluetoothAddressAsync(address),token);
        if (device == null) return null;
        var services = await Complete(device.GetGattServicesForUuidAsync(Service,BluetoothCacheMode.Uncached),token);
        if (services.Status != GattCommunicationStatus.Success || services.Services.Count != 1)
        {
            foreach (var extra in services.Services) extra.Dispose();
            return null;
        }
        using var service = services.Services[0];
        var input = await Complete(service.GetCharacteristicsForUuidAsync(Rx,BluetoothCacheMode.Uncached),token);
        var output = await Complete(service.GetCharacteristicsForUuidAsync(Tx,BluetoothCacheMode.Uncached),token);
        if (input.Status != GattCommunicationStatus.Success || output.Status != GattCommunicationStatus.Success ||
            input.Characteristics.Count != 1 || output.Characteristics.Count != 1) return null;
        var rx = input.Characteristics[0];
        var tx = output.Characteristics[0];
        if (!rx.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify) ||
            !tx.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse)) return null;
        var value = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Receive(GattCharacteristic _, GattValueChangedEventArgs args)
        {
            try
            {
                uint length = args.CharacteristicValue.Length;
                if (length is < 7 or > 512) return;
                using var reader = DataReader.FromBuffer(args.CharacteristicValue);
                var b = new byte[length];
                reader.ReadBytes(b);
                if (Parse(b) is int n) value.TrySetResult(n);
            }
            catch (Exception) { }
        }
        rx.ValueChanged += Receive;
        bool subscribed = false;
        try
        {
            subscribed = await Complete(rx.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify),token) == GattCommunicationStatus.Success;
            if (!subscribed) return null;
            token.ThrowIfCancellationRequested();
            using var writer = new DataWriter();
            writer.WriteBytes(Query());
            if (await Complete(tx.WriteValueAsync(writer.DetachBuffer(),GattWriteOption.WriteWithoutResponse),token)
                != GattCommunicationStatus.Success) return null;
            return await Task.WhenAny(value.Task,Task.Delay(4000,token)) == value.Task ? await value.Task : null;
        }
        finally
        {
            rx.ValueChanged -= Receive;
            if (subscribed)
            {
                using var limit = new CancellationTokenSource(1000);
                try { await Complete(rx.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None),limit.Token); }
                catch (Exception) { }
            }
        }
    }
#endif
}
