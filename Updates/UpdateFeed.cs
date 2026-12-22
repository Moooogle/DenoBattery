using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DenoBattery;

readonly record struct UpdateProgress(bool Delta, string Route, int Percent, string? File = null, int Bytes = 0);

[DataContract]
sealed partial class UpdateFeed
{
    internal const string Host = "https://deno-updates-moooogle.pages.dev";
    internal const string Accelerator = "https://gh-proxy.org/";
    internal const string GitHubFeed = "https://github.com/Moooogle/DenoBattery/releases/latest/download/stable.txt";
    internal string Route { get; private set; } = "Cloudflare";
    internal const int MaxFeed = 32768, MaxZip = 25 * 1024 * 1024;
    internal static readonly Version Current = new(typeof(UpdateFeed).Assembly.GetName().Version!.ToString(3));
    [DataMember] string product = "";
    [DataMember] string version = "";
    [DataMember] string sha256 = "";
    [DataMember] string mirror = "";
    [DataMember] Patch[]? patches = null;
    [DataMember] internal int size;
    [DataMember] internal string zh = "";
    [DataMember] internal string en = "";
    internal Version Version => new(version);
    internal bool Available => Version > Current && size > 0;
    internal string Archive => $"Deno-{version}-win-x64.zip";
    internal byte[] Signed = [];

    [DataContract]
    internal sealed class Patch
    {
        [DataMember] internal string from = "";
        [DataMember] internal int size;
        [DataMember] internal string sha256 = "";
        internal string Name(Version target) => $"Deno-{from}-to-{target}-win-x64.delta";
        internal void Verify(byte[] bytes) => VerifyHash(bytes, size, sha256);
    }

    internal IEnumerable<Patch> Patches => patches ?? [];
    internal Patch? PatchFor(Version source) => Patches.FirstOrDefault(p => p.from == source.ToString());
    internal Patch? ApplicablePatch => PatchFor(Current);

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
            (feed.size == 0 ? feed.sha256 != "" : !ValidHash(feed.sha256)) ||
            string.IsNullOrWhiteSpace(feed.zh) || string.IsNullOrWhiteSpace(feed.en) ||
            (feed.mirror != "" && !Regex.IsMatch(feed.mirror, @"\A[A-Za-z0-9_-]{1,100}\z")))
            throw new InvalidDataException();
        var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var patch in feed.Patches)
            if (patch == null || !Version.TryParse(patch.from, out var from) ||
                from.Build < 0 || from.Revision >= 0 || from.ToString(3) != patch.from ||
                from >= v || !sources.Add(patch.from) || patch.size <= 0 || patch.size >= feed.size ||
                !ValidHash(patch.sha256))
                throw new InvalidDataException();
        feed.ValidateFiles();
        feed.Signed = bytes;
        return feed;
    }

    private static bool ValidHash(string hash) => hash != null && Regex.IsMatch(hash, @"\A[0-9a-f]{64}\z");

    internal void VerifyZip(byte[] archive) => VerifyHash(archive, size, sha256);

    private static void VerifyHash(byte[] archive, int size, string sha256)
    {
        using var hash = SHA256.Create();
        if (size == 0 || archive.Length != size ||
            BitConverter.ToString(hash.ComputeHash(archive)).Replace("-", "").ToLowerInvariant() != sha256)
            throw new CryptographicException();
    }

    internal static bool Due(long last, long now) => last <= 0 || last > now || now - last >= TimeSpan.TicksPerDay;

    private static HttpClient Client() => new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

    internal static async Task<UpdateFeed> Check(CancellationToken token, HttpClient? client = null,
        Func<byte[], UpdateFeed>? verify = null)
    {
        using var own = client == null ? Client() : null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        async Task<UpdateFeed?> Read(string url)
        {
            try
            {
                var bytes = await UpdateTransfer.Fetch(client ?? own!, url, MaxFeed, 12, null, stop.Token)
                    .ConfigureAwait(false);
                var feed = verify == null ? Verify(bytes) : verify(bytes);
                feed.Route = UpdateTransfer.Route(url);
                return feed;
            }
            catch (Exception e) when (UpdateTransfer.CanRetry(e) || e is FormatException or SerializationException or ArgumentException)
            { return null; }
        }
        token.ThrowIfCancellationRequested();
        // A cached mirror may lag behind Pages. Give the other signed response a
        // short chance to supersede it without blocking on an unreachable host.
        var pending = new List<Task<UpdateFeed?>> { Read(Host + "/stable.txt"), Read(Accelerator + GitHubFeed) };
        UpdateFeed? best = null;
        try
        {
            while (pending.Count != 0)
            {
                var task = await Task.WhenAny(pending).ConfigureAwait(false);
                pending.Remove(task);
                var next = await task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (next == null) continue;
                if (best == null || next.Version > best.Version) best = next;
                if (pending.Count != 0 && best.Version >= Current)
                {
                    var other = pending[0];
                    if (await Task.WhenAny(other, Task.Delay(1500, token)).ConfigureAwait(false) != other) break;
                }
            }
            token.ThrowIfCancellationRequested();
            if (best == null || best.Version < Current)
            {
                var direct = await Read(GitHubFeed).ConfigureAwait(false);
                if (direct != null && (best == null || direct.Version > best.Version)) best = direct;
            }
            token.ThrowIfCancellationRequested();
            return best ?? throw new HttpRequestException("No verified update manifest");
        }
        finally { stop.Cancel(); }
    }

    private async Task<byte[]> FetchAsset(HttpClient client, string name, int bytes, Action<byte[]> verify,
        IProgress<UpdateProgress> progress, CancellationToken token, bool delta, UpdateLog? log, string? file = null)
    {
        string pages = Host + "/" + name;
        string github = $"https://github.com/Moooogle/{mirror}/releases/download/v{version}/{name}";
        string[] urls = mirror == "" ? [pages] : Route switch {
            "GH-Proxy" => [Accelerator + github, pages, github],
            "GitHub" => [github, Accelerator + github, pages],
            _ => [pages, Accelerator + github, github]
        };
        string kind = file != null ? "file" : delta ? "patch" : "full";
        return await UpdateTransfer.Download(client, urls, bytes, verify, (percent, route) => {
            if (percent == 100) log?.Write($"download={kind} route={route} bytes={bytes}", file);
            progress.Report(new(delta, route, percent, file, bytes));
        }, token, timeoutSeconds: 30 + bytes / 65536,
            onFailure: (route, error) => log?.Write($"download-failed={kind} route={route}", file, error))
            .ConfigureAwait(false);
    }

    internal async Task DownloadAndPrepare(IProgress<UpdateProgress> progress, CancellationToken token,
        Action<byte[]> prepare, HttpClient? client = null, Version? installed = null, string? root = null,
        Action<Dictionary<string, byte[]>>? prepareFiles = null, UpdateLog? log = null)
    {
        var source = installed ?? Current;
        if (Version <= source || size == 0) throw new InvalidOperationException();
        token.ThrowIfCancellationRequested();
        using var own = client == null ? Client() : null;
        var http = client ?? own!;
        log?.Write("start");
        if (files != null && root != null && prepareFiles != null)
        {
            var changes = await BuildChanges(root, source, http, progress, token, log).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (changes != null)
            {
                try { prepareFiles(changes); return; }
                catch (InvalidDataException e)
                {
                    token.ThrowIfCancellationRequested();
                    log?.Write("fallback=full reason=staged-files-rejected", error: e);
                }
            }
        }
        else if (PatchFor(source) is { } patch)
        {
            byte[]? delta = null;
            try
            {
                delta = await FetchAsset(http, patch.Name(Version), patch.size, patch.Verify,
                    progress, token, true, log).ConfigureAwait(false);
            }
            catch (Exception e) when (UpdateTransfer.CanRetry(e))
            {
                token.ThrowIfCancellationRequested();
                log?.Write("fallback=full reason=patch-download-failed", error: e);
            }
            if (delta != null)
            {
                token.ThrowIfCancellationRequested();
                try { prepare(delta); return; }
                catch (InvalidDataException e)
                {
                    token.ThrowIfCancellationRequested();
                    log?.Write("fallback=full reason=patch-rejected", error: e);
                }
            }
        }
        else log?.Write("fallback=full reason=no-compatible-patch-or-files");
        token.ThrowIfCancellationRequested();
        var full = await FetchAsset(http, Archive, size, VerifyZip, progress, token, false, log).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        prepare(full);
    }
}
