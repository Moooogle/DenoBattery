using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace DenoBattery;

static partial class UsbQueries
{
    [DataContract]
    sealed class RawmInfo
    {
        [DataMember(Name="battery")] public int? Percent { get; set; }
    }

    // RAWM HUB sends one JSON object across multiple unnumbered reports.
    // The receiver's own response and the radio response use separate streams.
    static async Task<int?> Rawm(UsbTarget d, Exchange send, Func<byte[],Task<bool>> write)
    {
        async Task<RawmInfo?> Info(bool radio)
        {
            byte[] Report(params byte[] body)
            {
                int offset = radio ? 2 : 1;
                var frame = new byte[65];
                if (radio) frame[1] = 0xc0;
                frame[offset] = (byte)(0x80 | body.Length);
                body.CopyTo(frame,offset+1);
                return frame;
            }
            var query = Report(1,13,3,0,0,0,0,0,0,0,0,0,0);
            BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).CopyTo(query,radio ? 8 : 7);
            if (!await write(query)) return null;
            List<byte> buffer = [];
            RawmInfo? info = null;
            bool Collect(byte[] r)
            {
                int pos = radio ? 2 : 1;
                if (r.Length != 65 || r[0] != 0 || radio && r[1] != 0xc0 || (r[pos] & 192) != 128) return false;
                int size = r[pos] & 63;
                if (size + pos >= r.Length || buffer.Count + size > 8192) return false;
                buffer.AddRange(r.Skip(pos+1).Take(size));
                while (buffer.Count >= 6)
                {
                    if (buffer[0] != 255 || buffer[1] != 255 || buffer[2] != 255 || buffer[3] != 255)
                    {
                        buffer.RemoveAt(0);
                        continue;
                    }
                    int length = (buffer[4] & 240) << 4 | buffer[5];
                    if (length < 2) return true;
                    if (length + 4 > buffer.Count) break;
                    if ((buffer[4] & 15) == 2)
                    {
                        byte[] json = buffer.Skip(6).Take(length-2).TakeWhile(x => x != 0).ToArray();
                        if (json.Length < 2 || json[0] != '{') return true;
                        try
                        {
                            using var body = new MemoryStream(json);
                            info = new DataContractJsonSerializer(typeof(RawmInfo)).ReadObject(body) as RawmInfo;
                        }
                        catch (Exception ex) when (ex is SerializationException or System.Xml.XmlException or FormatException) { }
                        return true;
                    }
                    buffer.RemoveRange(0,length + 4);
                }
                return false;
            }
            for (int i = 0; i < (radio ? 12 : 5); i++)
                if (await send(Report(14,4,0,0),Collect,80) != null) break;
            return info;
        }

        var result = await Info(false);
        if (result == null) return null;
        if (!d.Profile.Cable) result = await Info(true);
        return result?.Percent is >= 0 and <= 100 ? result.Percent : null;
    }
}
