using System.Net.Http;
using System.Security.Cryptography;

namespace DenoBattery;

static class UpdateTransfer
{
    internal static bool CanRetry(Exception e) => e is HttpRequestException or IOException or
        InvalidDataException or CryptographicException or OperationCanceledException or ObjectDisposedException or UriFormatException;

    internal static string Route(string url) => url.StartsWith(UpdateFeed.Accelerator, StringComparison.Ordinal)
        ? "GH-Proxy" : new Uri(url).Host == "github.com" ? "GitHub" : "Cloudflare";

    // Start one transfer. Add a route if the fastest outstanding request
    // stalls or fails, and keep any partial downloads alive until a verified win.
    internal static async Task<byte[]> Download(HttpClient client, string[] urls, int size,
        Action<byte[]> verify, Action<int, string> progress, CancellationToken token,
        int timeoutSeconds, int sampleMs = 3000, Action<string, Exception>? onFailure = null)
    {
        token.ThrowIfCancellationRequested();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = new List<Task<(byte[] data, string route)>>();
        object gate = new();
        int received = 0, percent = 0, next = 0;
        async Task<(byte[], string)> Attempt(string url)
        {
            var route = Route(url);
            try { return await Read(route, url).ConfigureAwait(false); }
            catch (Exception e) when (CanRetry(e))
            {
                if (!stop.IsCancellationRequested) onFailure?.Invoke(route, e);
                throw;
            }
        }
        async Task<(byte[], string)> Read(string route, string url)
        {
            var data = await Fetch(client, url, size, timeoutSeconds, bytes => {
                lock (gate)
                {
                    if (stop.IsCancellationRequested || bytes <= received) return;
                    received = bytes;
                    int value = Math.Min(99, (int)(100L * bytes / size));
                    if (value > percent) progress(percent = value, route);
                }
            }, stop.Token).ConfigureAwait(false);
            verify(data);
            return (data, route);
        }

        void Start()
        {
            token.ThrowIfCancellationRequested();
            string url = urls[next++];
            lock (gate) progress(percent, Route(url));
            pending.Add(Attempt(url));
        }
        try
        {
            Start();
            while (true)
            {
                int previous = Volatile.Read(ref received);
                var delay = Task.Delay(next < urls.Length ? sampleMs : Timeout.Infinite, stop.Token);
                var completed = await Task.WhenAny(pending.Cast<Task>().Append(delay)).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (completed == delay)
                {
                    if ((Volatile.Read(ref received) - previous) * 1000L < 128L * 1024 * sampleMs)
                        Start();
                    continue;
                }
                var attempt = pending.First(task => task == completed);
                pending.Remove(attempt);
                try
                {
                    var winner = await attempt.ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    lock (gate) progress(percent = 100, winner.route);
                    return winner.data;
                }
                catch (Exception e) when (CanRetry(e))
                {
                    token.ThrowIfCancellationRequested();
                    if (next < urls.Length) Start();
                    else if (pending.Count == 0) throw;
                }
            }
        }
        finally
        {
            stop.Cancel();
            foreach (var attempt in pending) _ = Observe(attempt);
        }
    }

    private static async Task Observe(Task task)
    {
        try { await task.ConfigureAwait(false); }
        catch (Exception) { /* Losing route, including cancellation during a read. */ }
    }

    private static bool SafeHttps(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0;

    internal static async Task<byte[]> Fetch(HttpClient client, string url, int limit, int seconds, Action<int>? report,
        CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var idle = TimeSpan.FromSeconds(15);
        timeout.CancelAfter(idle);
        var uri = new Uri(url);
        bool github = uri.Host == "github.com", proxy = uri.Host == "gh-proxy.org";
        for (int redirect = 0; redirect < 4; redirect++)
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if ((github || proxy) && (int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is Uri next)
            {
                uri = new Uri(uri, next);
                if (!SafeHttps(uri)) throw new InvalidDataException();
                var destination = uri;
                if (proxy)
                {
                    if (uri.Host != "gh-proxy.org" ||
                        !Uri.TryCreate(uri.AbsolutePath.Substring(1), UriKind.Absolute, out destination) ||
                        !SafeHttps(destination)) throw new InvalidDataException();
                }
                if (destination.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException();
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
            timeout.CancelAfter(idle);
            using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var abort = timeout.Token.Register(input.Dispose);
            using var output = new MemoryStream(limit);
            byte[] buffer = new byte[65536];
            int count;
            while ((count = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
            {
                timeout.CancelAfter(idle);
                if (output.Length + count > limit) throw new InvalidDataException();
                output.Write(buffer, 0, count);
                report?.Invoke((int)output.Length);
            }
            timeout.Token.ThrowIfCancellationRequested();
            return output.ToArray();
        }
        throw new HttpRequestException();
    }
}
