#if NETFRAMEWORK
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;
#endif

namespace DenoBattery;

// A Battery Service read can fill in for a missing Windows battery property.
// Never discover, pair, open a radio connection or touch a vendor control point.
static class BluetoothBatteryService
{
    internal static int? Parse(byte[] bytes) => bytes.Length == 1 && bytes[0] <= 100 ? bytes[0] : null;

    internal static async Task Fill(List<BatteryDevice> devices, IEnumerable<(string Id, ulong Address, string Model)> candidates,
        Func<ulong,string,Task<int?>> read)
    {
        foreach (var (id,address,model) in candidates)
        {
            if (devices.Any(d => d.Id == id)) continue;
            // The classic enumeration can already have a row for this BLE address.
            int index = devices.FindIndex(d=>d.Id=="bt-keyboard:" + address.ToString("X12"));
            if (index >= 0 && (devices[index].HasReading || devices[index].Name != model)) continue;
            if (await read(address,model) is not int level || level is < 0 or > 100) continue;
            if (index >= 0) devices[index] = devices[index] with {Percent=level};
            else devices.Add(new(id,model,DeviceKind.Keyboard,level,Connection.Bluetooth));
        }
    }

    internal static async Task<int?> Read(ulong address,string model)
    {
#if NETFRAMEWORK
        try
        {
            using var timeout = new CancellationTokenSource(1200);
            var token = timeout.Token;
            using var device = await G2Battery.Complete(BluetoothLEDevice.FromBluetoothAddressAsync(address),token);
            if (device == null || device.ConnectionStatus != BluetoothConnectionStatus.Connected ||
                device.BluetoothAddress != address || InputIdentity.WirelessKeyboard(device.Name) != model) return null;
            var services = await G2Battery.Complete(device.GetGattServicesForUuidAsync(
                GattServiceUuids.Battery,BluetoothCacheMode.Cached),token);
            try
            {
                if (services.Status != GattCommunicationStatus.Success || services.Services.Count != 1) return null;
                var result = await G2Battery.Complete(services.Services[0].GetCharacteristicsForUuidAsync(
                    GattCharacteristicUuids.BatteryLevel,BluetoothCacheMode.Cached),token);
                if (result.Status != GattCommunicationStatus.Success || result.Characteristics.Count != 1 ||
                    !result.Characteristics[0].CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read) ||
                    device.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;
                var value = await G2Battery.Complete(result.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached),token);
                if (value.Status != GattCommunicationStatus.Success || value.Value?.Length != 1 ||
                    device.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;
                using var reader = DataReader.FromBuffer(value.Value);
                return Parse([reader.ReadByte()]);
            }
            finally { foreach (var service in services.Services) service.Dispose(); }
        }
        catch (Exception) { return null; } // disconnected, timed out, or access denied
#else
        await Task.CompletedTask;
        return null;
#endif
    }
}
