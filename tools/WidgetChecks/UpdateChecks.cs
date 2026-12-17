using DenoBattery;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

static class UpdateChecks
{
    internal static void Run(Action<bool, string> check)
    {
        long now = DateTime.UtcNow.Ticks;
        check(UpdateFeed.Due(0, now) && UpdateFeed.Due(now-TimeSpan.TicksPerDay, now) &&
            !UpdateFeed.Due(now-TimeSpan.TicksPerDay+1, now) && UpdateFeed.Due(now+100, now),
            "每日检查间隔、首次启动和系统时间回拨");
        using var key = RSA.Create(2048);
        byte[] Sign(string version, byte[] data, string mirror = "")
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new {
                product = "DenoBattery-win-x64-v1", version, size = data.Length, zh = "新版", en = "New",
                sha256 = Convert.ToHexStringLower(SHA256.HashData(data)), mirror
            });
            var signature = key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(signature) + "\n").Concat(bytes).ToArray();
        }
        var signed = Sign("999.10.0", [1,2,3]);
        var feed = UpdateFeed.Verify(signed, key);
        check(feed.Available && !UpdateFeed.Verify(Sign("1.0.2", [1]), key).Available &&
            !UpdateFeed.Verify(Sign(UpdateFeed.Current.ToString(), [1]), key).Available, "只提供严格更新的版本");
        Reject<CryptographicException>(() => UpdateFeed.Verify(signed), "拒绝其它密钥的签名", check);
        signed[^2] ^= 1;
        Reject<CryptographicException>(() => UpdateFeed.Verify(signed, key), "拒绝被修改的版本清单", check);
        Reject<CryptographicException>(() => feed.VerifyZip([1,2,4]), "拒绝同长度损坏包", check);
        Reject<CryptographicException>(() => feed.VerifyZip([1,2]), "拒绝截断的更新包", check);
        Reject<InvalidDataException>(() => UpdateFeed.Verify(Sign("1.02.3", [1]), key), "拒绝不规范版本", check);
        var mirrored = UpdateFeed.Verify(Sign("999.10.0", [1,2,3], "Test"), key);
        var handler = new Mock((url, step) => step switch {
            1 when url == UpdateFeed.Host + "/" + mirrored.Archive => new(System.Net.HttpStatusCode.ServiceUnavailable),
            2 when url == "https://github.com/Moooogle/Test/releases/download/v999.10.0/" + mirrored.Archive =>
                new(System.Net.HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://release-assets.githubusercontent.com/test") } },
            3 when url == "https://release-assets.githubusercontent.com/test" =>
                new() { Content = new ByteArrayContent([1,2,3]) },
            _ => throw new InvalidOperationException(url)
        });
        using var client = new HttpClient(handler);
        var result = mirrored.Download(new Progress<int>(), default, client).GetAwaiter().GetResult();
        check(result.SequenceEqual(new byte[] {1,2,3}) && handler.Calls == 3, "主下载失败后按签名指定的镜像下载并校验");
        using var oversized = new HttpClient(new Mock((_,_) => new() { Content = new ByteArrayContent([1,2,3,4]) }));
        Reject<InvalidDataException>(() => feed.Download(new Progress<int>(), default, oversized).GetAwaiter().GetResult(),
            "拦截超出签名大小的下载", check);
        using var badRedirect = new HttpClient(new Mock((_,_) => new(System.Net.HttpStatusCode.Redirect) {
            Headers = { Location = new Uri("https://example.invalid/file") }
        }));
        Reject<InvalidDataException>(() => mirrored.Download(new Progress<int>(), default, badRedirect).GetAwaiter().GetResult(),
            "拒绝跳转到未授权的下载域名", check);
        Reject<OperationCanceledException>(() => mirrored.Download(new Progress<int>(), new CancellationToken(true), client)
            .GetAwaiter().GetResult(), "取消下载时不启用备用源", check);

        var temp = Directory.CreateTempSubdirectory("DenoUpdate-");
        try
        {
            string root = temp.FullName;
            foreach (string path in new[] { "../evil", "/etc/evil", "DenoBattery.exe:alt", "unexpected.dll", PortableUpdate.Exe })
            {
                using var data = new MemoryStream();
                using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
                using (var stream = zip.CreateEntry(path).Open()) stream.WriteByte(42);
                var bytes = data.ToArray();
                var release = UpdateFeed.Verify(Sign("999.10.0", bytes), key);
                Reject<InvalidDataException>(() => PortableUpdate.Unpack(release, bytes, Path.Combine(root, "test")), "拒绝越界、未知或残缺文件 " + path, check);
            }
            string work = Path.Combine(root, "work");
            void WriteSet(string dir, string text)
            {
                Directory.CreateDirectory(Path.Combine(dir, "Support"));
                foreach (var name in PortableUpdate.Files) File.WriteAllText(Path.Combine(dir, name), text);
            }
            WriteSet(root, "old");
            File.WriteAllText(Path.Combine(root, "mine.txt"), "keep");
            foreach (bool midCopy in new[] {true, false})
            {
                WriteSet(Path.Combine(work, "new"), "new");
                if (midCopy) File.Delete(Path.Combine(work, "new", "System.Buffers.dll"));
                Reject<IOException>(() => PortableUpdate.Install(root, work, () => throw new IOException()),
                    midCopy ? "中途缺文件触发回退" : "新版本启动失败触发回退", check);
                check(PortableUpdate.Files.All(name => File.ReadAllText(Path.Combine(root, name)) == "old"),
                    "回退后原文件全部恢复");
            }
            WriteSet(Path.Combine(work, "new"), "new");
            PortableUpdate.Install(root, work, () => {});
            check(PortableUpdate.Files.All(name => File.ReadAllText(Path.Combine(root, name)) == "new") &&
                File.ReadAllText(Path.Combine(root, "mine.txt")) == "keep", "原位更新保留用户其它文件");
        }
        finally { temp.Delete(true); }
    }

    sealed class Mock(Func<string, int, HttpResponseMessage> reply) : HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.Method != HttpMethod.Get || request.Content != null) throw new InvalidOperationException();
            return Task.FromResult(reply(request.RequestUri!.AbsoluteUri, ++Calls));
        }
    }

    private static void Reject<T>(Action act, string label, Action<bool,string> check) where T : Exception
    {
        try { act(); }
        catch (T) { check(true, label); return; }
        throw new InvalidOperationException(label);
    }

    internal static void Release(string directory, string site, Action<bool,string> check)
    {
        var feed = UpdateFeed.Verify(File.ReadAllBytes(Path.Combine(site, "stable.txt")));
        using var http = new HttpClient(new Mock((url, _) => url == UpdateFeed.Host + "/stable.txt"
            ? new() { Content = new ByteArrayContent(feed.Signed) } : throw new InvalidOperationException()));
        check(UpdateFeed.Check(default, http).GetAwaiter().GetResult().Version == feed.Version,
            "检查更新仅发送无参数 GET，客户端读取并验证签名");
        check(feed.Version == UpdateFeed.Current && !feed.Available, "发布签名、当前版本与更新判断一致");
        if (feed.size == 0)
        {
            check(!Directory.EnumerateFiles(site, "*.zip").Any(), "仅发布版本信息，无下载包");
            return;
        }
        var temp = Directory.CreateTempSubdirectory("DenoRelease-");
        try
        {
            PortableUpdate.Unpack(feed, File.ReadAllBytes(Path.Combine(site, feed.Archive)), temp.FullName);
            check(PortableUpdate.Files.All(name => File.ReadAllBytes(Path.Combine(directory, name))
                .SequenceEqual(File.ReadAllBytes(Path.Combine(temp.FullName, name)))), "正式签名 ZIP 经客户端校验解压后逐字节一致");
        }
        finally { temp.Delete(true); }
    }
}
