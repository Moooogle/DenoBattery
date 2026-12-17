using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DenoBattery;

[DataContract]
sealed class UpdateFeed
{
    internal const string Host = "https://deno-updates-moooogle.pages.dev";
    internal const int MaxFeed = 32768, MaxZip = 25 * 1024 * 1024;
    internal static readonly Version Current = new(typeof(UpdateFeed).Assembly.GetName().Version!.ToString(3));
    [DataMember] string product = "";
    [DataMember] string version = "";
    [DataMember] string sha256 = "";
    [DataMember] string mirror = "";
    [DataMember] internal int size;
    [DataMember] internal string zh = "";
    [DataMember] internal string en = "";
    internal Version Version => new(version);
    internal bool Available => Version > Current && size > 0;
    internal string Archive => $"Deno-{version}-win-x64.zip";
    internal byte[] Signed = [];

    // One response contains the detached signature line and exact UTF-8 JSON bytes.
    internal static UpdateFeed Verify(byte[] bytes)
    {
        using var resource = typeof(UpdateFeed).Assembly.GetManifestResourceStream("UpdateKey")!;
        using var reader = new StreamReader(resource);
        using var key = RSA.Create();
        key.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(reader.ReadToEnd()), Exponent = [1,0,1] });
        return Verify(bytes, key);
    }

    internal static UpdateFeed Verify(byte[] bytes, RSA key)
    {
        int offset = Array.IndexOf(bytes, (byte)'\n') + 1;
        if (bytes.Length > MaxFeed || offset <= 1) throw new InvalidDataException();
        byte[] signature = Convert.FromBase64String(Encoding.ASCII.GetString(bytes, 0, offset - 1));
        if (!key.VerifyData(bytes, offset, bytes.Length - offset, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new CryptographicException();
        using var body = new MemoryStream(bytes, offset, bytes.Length - offset, false);
        var feed = (UpdateFeed)new DataContractJsonSerializer(typeof(UpdateFeed)).ReadObject(body)!;
        if (feed.product != "DenoBattery-win-x64-v1" || !Version.TryParse(feed.version, out var v) ||
            v.Build < 0 || v.Revision >= 0 || v.ToString(3) != feed.version ||
            feed.size < 0 || feed.size > MaxZip ||
            (feed.size == 0 ? feed.sha256 != "" : !Regex.IsMatch(feed.sha256, @"\A[0-9a-f]{64}\z")) ||
            string.IsNullOrWhiteSpace(feed.zh) || string.IsNullOrWhiteSpace(feed.en) ||
            (feed.mirror != "" && !Regex.IsMatch(feed.mirror, @"\A[A-Za-z0-9_-]{1,100}\z")))
            throw new InvalidDataException();
        feed.Signed = bytes;
        return feed;
    }

    internal void VerifyZip(byte[] archive)
    {
        using var hash = SHA256.Create();
        if (size == 0 || archive.Length != size ||
            BitConverter.ToString(hash.ComputeHash(archive)).Replace("-", "").ToLowerInvariant() != sha256)
            throw new CryptographicException();
    }

    internal static bool Due(long last, long now) => last <= 0 || last > now || now - last >= TimeSpan.TicksPerDay;

    private static HttpClient Client() => new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

    internal static async Task<UpdateFeed> Check(CancellationToken token, HttpClient? client = null)
    {
        using var own = client == null ? Client() : null;
        return Verify(await Fetch(client ?? own!, Host + "/stable.txt", MaxFeed, 12, null, token).ConfigureAwait(false));
    }

    internal async Task<byte[]> Download(IProgress<int> progress, CancellationToken token, HttpClient? client = null)
    {
        if (!Available) throw new InvalidOperationException();
        using var own = client == null ? Client() : null;
        client ??= own!;
        byte[] data;
        try { data = await Fetch(client, Host + "/" + Archive, size, 120, progress, token).ConfigureAwait(false); }
        catch (Exception e) when (mirror != "" && !token.IsCancellationRequested &&
            e is HttpRequestException or IOException or OperationCanceledException)
        {
            data = await Fetch(client, $"https://github.com/Moooogle/{mirror}/releases/download/v{version}/{Archive}",
                size, 120, progress, token, true).ConfigureAwait(false);
        }
        VerifyZip(data);
        return data;
    }

    private static async Task<byte[]> Fetch(HttpClient client, string url, int limit, int seconds, IProgress<int>? progress,
        CancellationToken token, bool github = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        var uri = new Uri(url);
        for (int redirect = 0; redirect < 4; redirect++)
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (github && (int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is Uri next)
            {
                uri = new Uri(uri, next);
                if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length > 0 ||
                    uri.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException();
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
            using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var abort = timeout.Token.Register(input.Dispose);
            using var output = new MemoryStream(limit);
            byte[] buffer = new byte[65536];
            int previous = -1, count;
            while ((count = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (output.Length + count > limit) throw new InvalidDataException();
                output.Write(buffer, 0, count);
                int value = (int)(output.Length * 100 / limit);
                if (previous != value) progress?.Report(previous = value);
            }
            timeout.Token.ThrowIfCancellationRequested();
            return output.ToArray();
        }
        throw new HttpRequestException();
    }
}
