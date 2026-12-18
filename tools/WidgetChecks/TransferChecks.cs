using DenoBattery;
using System.Security.Cryptography;

static class TransferChecks
{
    const string Primary = "https://primary.invalid/file", Backup = "https://github.com/file";
    static readonly byte[] Data = new byte[32768];

    sealed class Handler(Func<CancellationToken, Task<HttpResponseMessage>> primary,
        Func<HttpResponseMessage> backup) : HttpMessageHandler
    {
        internal int Mirrors;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsoluteUri == Primary) return primary(token);
            if (request.RequestUri!.AbsoluteUri != Backup) throw new InvalidOperationException();
            Interlocked.Increment(ref Mirrors);
            return Task.FromResult(backup());
        }
    }

    sealed class PauseAfter(int bytes, Task resume) : MemoryStream(Data)
    {
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        {
            if (Position != 0) await resume.WaitAsync(token);
            return Read(buffer, offset, Math.Min(count, bytes));
        }
    }

    static HttpResponseMessage Good() => new() { Content = new ByteArrayContent(Data) };
    static async Task Transfer(Handler handler, CancellationToken token = default)
    {
        using var client = new HttpClient(handler);
        var reports = new List<(int percent, bool mirror)>();
        var result = await UpdateTransfer.Download(client, [Primary, Backup], Data.Length, bytes => {
            if (!bytes.SequenceEqual(Data)) throw new CryptographicException();
        }, (percent, route) => reports.Add((percent, route == "GitHub")), token, timeoutSeconds: 3, sampleMs: 30)
            .WaitAsync(TimeSpan.FromSeconds(5));
        if (!result.SequenceEqual(Data) || reports[^1].percent != 100 ||
            reports.Any(r => r.mirror) != (handler.Mirrors > 0) ||
            !reports.Select(r => r.percent).SequenceEqual(reports.Select(r => r.percent).Order()))
            throw new InvalidOperationException("Unexpected download result or progress");
    }

    internal static async Task Run(Action<bool, string> check)
    {
        var fast = new Handler(_ => Task.FromResult(Good()), Good);
        await Transfer(fast);
        check(fast.Mirrors == 0, "主站正常时不额外请求镜像");

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new Handler(async token => {
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { stopped.TrySetResult(); }
            throw new InvalidOperationException();
        }, Good);
        await Transfer(slow);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(2));
        check(slow.Mirrors == 1, "首包过慢时镜像先完成，取消主站请求");

        foreach (int bytes in new[] { 128, 16384 })
        {
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var stalled = new Handler(_ => Task.FromResult(new HttpResponseMessage {
                Content = new StreamContent(new PauseAfter(bytes, pending.Task))
            }), Good);
            await Transfer(stalled);
            check(stalled.Mirrors == 1, bytes == 128 ? "持续低速时启用镜像" : "先快后停时启用镜像");
        }

        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var invalid = new Handler(_ => Task.FromResult(new HttpResponseMessage {
            Content = new StreamContent(new PauseAfter(1024, resume.Task))
        }), () => {
            resume.SetResult();
            return new() { Content = new ByteArrayContent([1]) };
        });
        await Transfer(invalid);
        check(invalid.Mirrors == 1, "镜像先返回坏包时保留可用的主站下载");

        using var cancel = new CancellationTokenSource();
        var cancelling = new Handler(async token => {
            cancel.Cancel();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        }, Good);
        try { await Transfer(cancelling, cancel.Token); throw new InvalidOperationException(); }
        catch (OperationCanceledException) { check(cancelling.Mirrors == 0, "下载期间取消不启用镜像"); }
    }
}
