using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace DenoBattery;

static partial class DeviceReader
{
    // Synchronous Windows HID feature calls cannot always be cancelled. Never
    // stack another poll on a blocked handle or wait indefinitely for a driver.
    static readonly HashSet<string> Busy = new(StringComparer.OrdinalIgnoreCase);
    static async Task<BatteryDevice[]> PollBounded(UsbTarget target)
    {
        bool shared = target.Profile.Protocol == BatteryProtocol.HidPlus;
        BatteryDevice[] missed = shared ? [] : [target.Reading(null)];
        string path = target.Port.Path;
        lock (Busy) if (!Busy.Add(path)) return missed;
        var work = Task.Run(async () =>
        {
            try
            {
                using var channel = new HidChannel(target);
                if (shared) return await HidPlus.Read(target, channel.Send);
                var percent = await UsbQueries.Poll(target, channel.Send);
                return new[] { target.Reading(percent) };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or
                OperationCanceledException or ArgumentException or InvalidOperationException)
            {
                return missed;
            }
            finally { lock (Busy) Busy.Remove(path); }
        });
        var done = await Task.WhenAny(work, Task.Delay(target.Passive ? 6000 : shared ? 3500 : 1800));
        return done == work ? await work : missed;
    }

    sealed class HidChannel : IDisposable
    {
        readonly UsbTarget target;
        readonly SafeFileHandle? feature;
        readonly FileStream? stream;
        readonly int input;

        public HidChannel(UsbTarget device)
        {
            target = device;
            var port = device.Listener ?? device.Port;
            input = port.Input;
            try
            {
                if (device.Feature)
                {
                    // Windows owns the Razer mouse input stream. Request no stream
                    // access and exchange only HID feature reports on this handle.
                    uint access = device.Profile.Protocol == BatteryProtocol.Razer ? 0u : 0xc0000000u;
                    feature = CreateFileW(device.Port.Path, access, 3, 0, 3, 0, 0);
                    if (feature.IsInvalid) throw new IOException();
                    if (device.Listener == null) return;
                }
                bool listen = device.Passive || device.Listener != null;
                var handle = CreateFileW(port.Path, listen ? 0x80000000u : 0xc0000000u, 3, 0, 3, 0x40000000, 0);
                try
                {
                    if (handle.IsInvalid) throw new IOException();
                    stream = new FileStream(handle, listen ? FileAccess.Read : FileAccess.ReadWrite, 1, true);
                }
                catch { handle.Dispose(); throw; }
            }
            catch { Dispose(); throw; }
        }

        public async Task<byte[]?> Send(byte[]? request, Func<byte[], bool> accept, int milliseconds)
        {
            if (feature != null)
            {
                if (request == null || !HidD_SetFeature(feature, request, request.Length)) return null;
                if (stream == null)
                {
                    var timer = Stopwatch.StartNew();
                    for (int attempt = 0; attempt < 12 && timer.ElapsedMilliseconds < milliseconds; attempt++)
                    {
                        // Allow the wireless round trip before the first GET (up to 60 ms).
                        await Task.Delay(attempt == 0 && target.Profile.Protocol == BatteryProtocol.Razer ? 65 : 12);
                        byte[] response = new byte[request.Length];
                        response[0] = request[0];
                        if (HidD_GetFeature(feature, response, response.Length) && accept(response)) return response;
                    }
                    return null;
                }
            }
            if (stream == null) return null;
            using var timeout = new CancellationTokenSource(milliseconds);
            try
            {
                if (request != null && !target.Feature)
                    await stream.WriteAsync(request, 0, request.Length, timeout.Token);
                var buffer = new byte[input];
                while (!timeout.IsCancellationRequested)
                {
                    int length = await stream.ReadAsync(buffer, 0, buffer.Length, timeout.Token);
                    if (length == 0) break;
                    if (length == input && accept(buffer)) return buffer;
                }
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
            return null;
        }

        public void Dispose()
        {
            stream?.Dispose();
            feature?.Dispose();
        }
    }

    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] buffer, int size);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] buffer, int size);
}
