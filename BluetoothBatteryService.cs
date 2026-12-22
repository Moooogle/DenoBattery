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

    internal static async Task Fill(List<BatteryDevice> devices, IEnumerable<(string Id, ulong Address)> candidates,
        Func<ulong,Task<int?>> read)
    {
        foreach (var (id,address) in candidates)
        {
            if (devices.Any(d => d.Id == id)) continue;
            if (await read(address) is int level && level is >= 0 and <= 100)
                devices.Add(new(id,"AULA S98",DeviceKind.Keyboard,level,Connection.Bluetooth));
        }
    }

    internal static async Task<int?> Read(ulong address)
    {
#if NETFRAMEWORK
        try
        {
            using var timeout = new CancellationTokenSource(1200);
            var token = timeout.Token;
            using var device = await G2Battery.Complete(BluetoothLEDevice.FromBluetoothAddressAsync(address),token);
            if (device == null || device.ConnectionStatus != BluetoothConnectionStatus.Connected ||
                device.BluetoothAddress != address || InputIdentity.WirelessKeyboard(device.Name) != "AULA S98") return null;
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
