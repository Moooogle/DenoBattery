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
        byte[] Sign(string version, byte[] data, string mirror = "", object[]? patches = null, object[]? files = null)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new {
                product = "DenoBattery-win-x64-v1", version, size = data.Length, zh = "新版", en = "New",
                sha256 = Convert.ToHexStringLower(SHA256.HashData(data)), mirror, patches, files
            });
            var signature = key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(signature) + "\n").Concat(bytes).ToArray();
        }
        var signed = Sign("999.10.0", [1,2,3]);
        var feed = UpdateFeed.Verify(signed, key);
        var hash = Convert.ToHexStringLower(SHA256.HashData([42]));
        object Entry(string name, int size = 1) => new { name, size, packed = 1, sha256 = hash, digest = hash };
        var all = PortableUpdate.Files.Select(name => Entry(name)).ToArray();
        foreach (var invalid in new[] { all[..^1], [..all, all[0]], [Entry("../bad"), ..all[1..]],
            [Entry(PortableUpdate.Exe, PortableUpdate.MaxUnpacked), ..all[1..]] })
            Reject<InvalidDataException>(() => UpdateFeed.Verify(Sign("999.10.0", [1], files: invalid), key),
                "拒绝缺项、重复、越界路径或超出解压预算的单文件清单", check);
        check(feed.Available && !UpdateFeed.Verify(Sign("1.0.2", [1]), key).Available &&
            !UpdateFeed.Verify(Sign(UpdateFeed.Current.ToString(), [1]), key).Available, "只提供严格更新的版本");
        Reject<CryptographicException>(() => UpdateFeed.Verify(signed), "拒绝其它密钥的签名", check);
        signed[^2] ^= 1;
        Reject<CryptographicException>(() => UpdateFeed.Verify(signed, key), "拒绝被修改的版本清单", check);
        Reject<CryptographicException>(() => feed.VerifyZip([1,2,4]), "拒绝同长度损坏包", check);
        Reject<CryptographicException>(() => feed.VerifyZip([1,2]), "拒绝截断的更新包", check);
        Reject<InvalidDataException>(() => UpdateFeed.Verify(Sign("1.02.3", [1]), key), "拒绝不规范版本", check);
        var mirrored = UpdateFeed.Verify(Sign("999.10.0", [1,2,3], "Test"), key);
        string accelerated = UpdateFeed.Accelerator + UpdateFeed.GitHubFeed;
        var latest = Sign("999.10.0", [1,2,3], "Test");
        UpdateFeed CheckSources(Func<string, int, HttpResponseMessage> reply)
        {
            using var http = new HttpClient(new Mock(reply));
            return UpdateFeed.Check(default, http, bytes => UpdateFeed.Verify(bytes, key)).GetAwaiter().GetResult();
        }
        static HttpResponseMessage Bytes(byte[] value) => new() { Content = new ByteArrayContent(value) };
        static HttpResponseMessage Redirect(string url) => new(System.Net.HttpStatusCode.Redirect) {
            Headers = { Location = new Uri(url) }
        };
        var viaProxy = CheckSources((url, _) => url switch {
            UpdateFeed.Host + "/stable.txt" => Bytes("invalid"u8.ToArray()),
            UpdateFeed.Accelerator + UpdateFeed.GitHubFeed => Redirect(UpdateFeed.Accelerator + "https://release-assets.githubusercontent.com/test"),
            UpdateFeed.Accelerator + "https://release-assets.githubusercontent.com/test" => Bytes(latest),
            _ => throw new InvalidOperationException(url)
        });
        check(viaProxy.Route == "GH-Proxy" && viaProxy.Version == mirrored.Version,
            "主站不可用时通过 GitHub 加速线路独立验签清单");
        var newer = CheckSources((url, _) => Bytes(url == accelerated ? latest : Sign("998.0.0", [1])));
        check(newer.Version == mirrored.Version, "清单版本不一致时选取较新的有效签名");
        var direct = CheckSources((url, _) => url == UpdateFeed.GitHubFeed ? Bytes(latest) : Bytes(signed));
        check(direct.Route == "GitHub", "前两条清单签名错误时直连 GitHub");
        var stale = CheckSources((url, _) => url == UpdateFeed.GitHubFeed ? Bytes(latest) : Bytes(Sign("1.0.0", [1])));
        check(stale.Version == mirrored.Version, "遇到早于本机的过期清单时直连 GitHub 复查");
        Reject<HttpRequestException>(() => CheckSources((_, _) => Bytes(signed)), "所有清单签名无效时不提供更新", check);
        foreach (var url in new[] { "https://example.invalid", "http://gh-proxy.org/https://github.com/a",
            UpdateFeed.Accelerator + "https://example.invalid/", UpdateFeed.Accelerator + "https://github.com:8080/" })
        {
            using var http = new HttpClient(new Mock((_, n) => n == 1 ? Redirect(url) : throw new InvalidOperationException()));
            Reject<InvalidDataException>(() => UpdateTransfer.Fetch(http, accelerated, 32, 2, null, default)
                .GetAwaiter().GetResult(), "拒绝加速线路的非法跳转 " + url, check);
        }
        var handler = new Mock((url, step) => step switch {
            1 when url == UpdateFeed.Host + "/" + mirrored.Archive => new(System.Net.HttpStatusCode.ServiceUnavailable),
            2 when url == UpdateFeed.Accelerator + "https://github.com/Moooogle/Test/releases/download/v999.10.0/" + mirrored.Archive => Bytes([1,2,4]),
            3 when url == "https://github.com/Moooogle/Test/releases/download/v999.10.0/" + mirrored.Archive =>
                new(System.Net.HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://release-assets.githubusercontent.com/test") } },
            4 when url == "https://release-assets.githubusercontent.com/test" =>
                new() { Content = new ByteArrayContent([1,2,3]) },
            _ => throw new InvalidOperationException(url)
        });
        using var client = new HttpClient(handler);
        static byte[] Download(UpdateFeed offer, HttpClient http, CancellationToken token = default)
        {
            byte[] result = [];
            offer.DownloadAndPrepare(new Progress<UpdateProgress>(), token, data => result = data, http)
                .GetAwaiter().GetResult();
            return result;
        }
        var result = Download(mirrored, client);
        check(result.SequenceEqual(new byte[] {1,2,3}) && handler.Calls == 4, "前两条线路失败后直连 GitHub 并校验");
        using var quick = new HttpClient(new Mock((url, n) => n == 1 &&
            url == UpdateFeed.Accelerator + "https://github.com/Moooogle/Test/releases/download/v999.10.0/" + mirrored.Archive
            ? Bytes([1,2,3]) : throw new InvalidOperationException(url)));
        check(Download(viaProxy, quick).SequenceEqual(new byte[] {1,2,3}), "加速清单胜出后优先走加速直链");
        using var oversized = new HttpClient(new Mock((_,_) => new() { Content = new ByteArrayContent([1,2,3,4]) }));
        Reject<InvalidDataException>(() => Download(feed, oversized),
            "拦截超出签名大小的下载", check);
        using var badRedirect = new HttpClient(new Mock((_,_) => new(System.Net.HttpStatusCode.Redirect) {
            Headers = { Location = new Uri("https://example.invalid/file") }
        }));
        Reject<InvalidDataException>(() => Download(mirrored, badRedirect),
            "拒绝跳转到未授权的下载域名", check);
        Reject<OperationCanceledException>(() => Download(mirrored, client, new CancellationToken(true)),
            "取消下载时不启用备用源", check);

        byte[] delta = [9, 8], full = [1, 2, 3];
        var patch = new { from = UpdateFeed.Current.ToString(), size = delta.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(delta)) };
        var incremental = UpdateFeed.Verify(Sign("999.10.0", full, patches: [patch]), key);
        Reject<InvalidDataException>(() => UpdateFeed.Verify(Sign("999.10.0", full, patches: [patch, patch]), key),
            "拒绝重复的补丁来源版本", check);
        Reject<InvalidDataException>(() => UpdateFeed.Verify(Sign("999.10.0", full,
            patches: [new { from = "../bad", size = 1, patch.sha256 }]), key), "拒绝非法补丁版本", check);
        Reject<InvalidDataException>(() => UpdateFeed.Verify(Sign("999.10.0", full,
            patches: [new { patch.from, size = full.Length, patch.sha256 }]), key), "补丁必须小于整包", check);
        var requests = new List<string>();
        var patchUrl = $"{UpdateFeed.Host}/Deno-{UpdateFeed.Current}-to-999.10.0-win-x64.delta";
        var zipUrl = UpdateFeed.Host + "/" + incremental.Archive;
        using var patchClient = new HttpClient(new Mock((url, _) => {
            requests.Add(url);
            return new() { Content = new ByteArrayContent(url == patchUrl ? delta : full) };
        }));
        check(Download(incremental, patchClient).SequenceEqual(delta) && requests.SequenceEqual([patchUrl]),
            "只下载匹配本机版本的补丁");
        requests.Clear();
        var skipped = UpdateFeed.Verify(Sign("999.10.0", full, patches: [new { from = "1.0.0", patch.size, patch.sha256 }]), key);
        check(Download(skipped, patchClient).SequenceEqual(full) && requests.SequenceEqual([zipUrl]),
            "没有匹配补丁时直取整包");
        requests.Clear();
        var prepared = new List<byte[]>();
        incremental.DownloadAndPrepare(new Progress<UpdateProgress>(), default, bytes => {
            if (bytes.SequenceEqual(delta)) throw new InvalidDataException();
            prepared.Add(bytes);
        }, patchClient).GetAwaiter().GetResult();
        check(requests.SequenceEqual([patchUrl, zipUrl]) && prepared.Single().SequenceEqual(full),
            "合成失败只回退一次且只安装整包");
        requests.Clear();
        using var cancelled = new CancellationTokenSource();
        Reject<OperationCanceledException>(() => incremental.DownloadAndPrepare(new Progress<UpdateProgress>(),
            cancelled.Token, _ => { cancelled.Cancel(); throw new InvalidDataException(); }, patchClient)
            .GetAwaiter().GetResult(), "补丁阶段取消不再回退整包", check);
        check(requests.SequenceEqual([patchUrl]), "取消后没有额外请求");
        var corrupt = new Mock((url, _) => new() { Content = new ByteArrayContent(url == patchUrl ? [8, 9] : full) });
        using var corruptClient = new HttpClient(corrupt);
        check(Download(incremental, corruptClient).SequenceEqual(full) && corrupt.Calls == 2,
            "补丁哈希不符时自动取整包");
        var alternate = UpdateFeed.Verify(Sign("999.10.0", full, "Test", [patch]), key);
        var repair = new Mock((url, step) => step switch {
            1 when url == patchUrl => new() { Content = new ByteArrayContent([8, 9]) },
            2 when url == $"{UpdateFeed.Accelerator}https://github.com/Moooogle/Test/releases/download/v999.10.0/{alternate.ApplicablePatch!.Name(alternate.Version)}" =>
                new() { Content = new ByteArrayContent(delta) },
            _ => throw new InvalidOperationException(url)
        });
        using var repairClient = new HttpClient(repair);
        check(Download(alternate, repairClient).SequenceEqual(delta) && repair.Calls == 2,
            "主站补丁损坏时优先取镜像补丁");
        TransferChecks.Run(check).GetAwaiter().GetResult();

        var temp = Directory.CreateTempSubdirectory("DenoUpdate-");
        try
        {
            string root = temp.FullName;
            var log = new UpdateLog(UpdateFeed.Current, feed.Version, root);
            string fileLog = Path.Combine(root, "update.log");
            File.WriteAllText(fileLog, new string('x', 256 * 1024));
            log.Write("repair-failed", root, new IOException(root));
            string record = File.ReadAllText(fileLog);
            check(File.Exists(fileLog + ".1") && record.Contains("IOException") && !record.Contains(root),
                "更新日志自动轮换并排除路径和原始异常信息");
            new UpdateLog(UpdateFeed.Current, feed.Version, fileLog).Write("unwritable");
            check(File.ReadAllText(fileLog) == record, "日志无法写入时不影响更新");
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
            void InvalidPatch(int offset, int length, int size = 3)
            {
                using var buffer = new MemoryStream();
                using (var writer = new BinaryWriter(new GZipStream(buffer, CompressionMode.Compress, true)))
                {
                    writer.Write("DND1"u8);
                    writer.Write(3);
                    writer.Write(size);
                    writer.Write(SHA256.HashData("old"u8));
                    writer.Write(SHA256.HashData("new"u8));
                    writer.Write(offset);
                    writer.Write(length);
                }
                UpdateDelta.Restore(buffer.ToArray(), root, Path.Combine(work, "invalid"));
            }
            Reject<InvalidDataException>(() => InvalidPatch(1, 3), "拒绝越过源文件的复制指令", check);
            Reject<InvalidDataException>(() => InvalidPatch(0, 0), "拒绝零长度补丁指令", check);
            Reject<InvalidDataException>(() => InvalidPatch(0, 1, int.MaxValue), "拒绝超出解压上限的补丁", check);
            Reject<EndOfStreamException>(() => InvalidPatch(-1, 3), "拒绝截断的补丁内容", check);
            Reject<CryptographicException>(() => InvalidPatch(0, 3), "还原结果哈希错误时拒绝写入", check);
            check(!Directory.EnumerateFiles(Path.Combine(work, "invalid"), "*", SearchOption.AllDirectories).Any(),
                "校验失败的文件没有落盘");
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

    // Check the real published artifacts on a disposable copy. Never launch an
    // executable or write to the original release directories.
    internal static void Online(string site, string sourceVersion, Action<bool,string> check)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false,
            UseCookies = false, UseProxy = false });
        var feed = UpdateFeed.Check(default, http).GetAwaiter().GetResult();
        check(feed.Signed.SequenceEqual(File.ReadAllBytes(Path.Combine(site, "stable.txt"))),
            $"直连清单与本次发布一致 · {feed.Route} · {feed.Version}");
        var source = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(site))!, "updates-" + Version.Parse(sourceVersion));
        var old = UpdateFeed.Verify(File.ReadAllBytes(Path.Combine(source, "stable.txt")));
        var patch = feed.PatchFor(old.Version) ?? throw new InvalidDataException("Missing patch");
        var temp = Directory.CreateTempSubdirectory("DenoOnline-");
        try
        {
            var root = Path.Combine(temp.FullName, "旧版 Deno");
            var work = Path.Combine(root, ".deno-update-test");
            var reference = Path.Combine(temp.FullName, "reference");
            PortableUpdate.Unpack(old, File.ReadAllBytes(Path.Combine(source, old.Archive)), root);
            PortableUpdate.Unpack(feed, File.ReadAllBytes(Path.Combine(site, feed.Archive)), reference);
            if (feed.Version==UpdateFeed.Current && old.Version==feed.Patches.Max(p=>Version.Parse(p.from)))
            {
                var startup=Directory.CreateDirectory(Path.Combine(temp.FullName,"仅有主程序")).FullName;
                File.Copy(Path.Combine(reference,PortableUpdate.Exe),Path.Combine(startup,PortableUpdate.Exe));
                UpdateFeed.RepairStartup(startup,new TraceTransfer(),default,http).GetAwaiter().GetResult();
                check(PortableUpdate.Files.Where(LaunchDiagnostics.IsStartupFile).All(name=>
                    File.ReadAllBytes(Path.Combine(startup,name)).SequenceEqual(File.ReadAllBytes(Path.Combine(reference,name)))),
                    "在线同版本修复从单独的主程序补齐启动文件，逐字节匹配正式 ZIP");
            }
            feed.DownloadAndPrepare(new TraceTransfer(), default, bytes => {
                check(bytes.Length == patch.size, $"直连取得补丁 {bytes.Length} 字节，无整包回退");
                PortableUpdate.Unpack(feed, bytes, Path.Combine(work, "new"), root, old.Version);
                PortableUpdate.Install(root, work, () => check(PortableUpdate.Files.All(name =>
                    File.ReadAllBytes(Path.Combine(root, name)).SequenceEqual(File.ReadAllBytes(Path.Combine(reference, name)))),
                    $"{old.Version} → {feed.Version} 全部文件与签名 ZIP 一致"));
            }, http, old.Version).GetAwaiter().GetResult();
            if (feed.files != null)
            {
                var broken = Path.Combine(temp.FullName, "缺少说明的副本");
                var repair = Path.Combine(broken, ".deno-repair-test");
                var folder = Path.Combine(repair, "new");
                PortableUpdate.Unpack(old, File.ReadAllBytes(Path.Combine(source, old.Archive)), broken);
                File.Delete(Path.Combine(broken, "QUICKSTART.txt"));
                var log = new UpdateLog(old.Version, feed.Version, temp.FullName);
                feed.DownloadAndPrepare(new TraceTransfer(), default,
                    _ => throw new InvalidOperationException("Unexpected full package"), http, old.Version, broken,
                    changes => {
                        UpdateFeed.Stage(folder, changes);
                        var changed = feed.VerifyStaged(broken, folder);
                        PortableUpdate.Install(broken, repair, () => {}, changed);
                    }, log).GetAwaiter().GetResult();
                var lines = File.ReadAllLines(Path.Combine(temp.FullName, "update.log"));
                check(lines.Count(l => l.Contains("download=file")) == 1 &&
                    lines.Any(l => l.Contains("download=file") && l.Contains("file=QUICKSTART.txt")) &&
                    PortableUpdate.Files.All(name => File.ReadAllBytes(Path.Combine(broken, name))
                        .SequenceEqual(File.ReadAllBytes(Path.Combine(reference, name)))),
                    "在线增量更新仅额外下载缺失的说明文档，全部文件与正式 ZIP 一致");
            }
        }
        finally { temp.Delete(true); }
    }

    sealed class TraceTransfer : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress p) => Console.WriteLine($"{p.Route} {p.File ?? (p.Delta ? "delta" : "zip")} {p.Percent}%");
    }

    internal static void Release(string directory, string site, Action<bool,string> check)
    {
        var feed = UpdateFeed.Verify(File.ReadAllBytes(Path.Combine(site, "stable.txt")));
        using var http = new HttpClient(new Mock((url, _) => url is UpdateFeed.Host + "/stable.txt" or UpdateFeed.Accelerator + UpdateFeed.GitHubFeed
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
            FileUpdateChecks.Run(feed, site, temp.FullName, check);
            foreach (var patch in feed.Patches)
            {
                var source = Path.Combine(Path.GetDirectoryName(directory)!, "updates-" + patch.from);
                var old = UpdateFeed.Verify(File.ReadAllBytes(Path.Combine(source, "stable.txt")));
                if (old.Version.ToString() != patch.from) throw new InvalidDataException();
                var root = Path.Combine(temp.FullName, patch.from);
                PortableUpdate.Unpack(old, File.ReadAllBytes(Path.Combine(source, old.Archive)), root);
                var target = root + "-new";
                var delta = File.ReadAllBytes(Path.Combine(site, patch.Name(feed.Version)));
                PortableUpdate.Unpack(feed, delta, target, root, old.Version);
                check(PortableUpdate.Files.All(name => File.ReadAllBytes(Path.Combine(target, name))
                    .SequenceEqual(File.ReadAllBytes(Path.Combine(temp.FullName, name)))),
                    $"{old.Version} → {feed.Version} 补丁还原全部文件与正式 ZIP 逐字节一致（{delta.Length} 字节）");
                var path = Path.Combine(root, PortableUpdate.Exe);
                var binary = File.ReadAllBytes(path);
                binary[^1] ^= 1;
                File.WriteAllBytes(path, binary);
                Reject<CryptographicException>(() => PortableUpdate.Unpack(feed, delta, root + "-bad", root, old.Version),
                    "拒绝被修改的旧文件 " + patch.from, check);
            }
        }
        finally { temp.Delete(true); }
    }
}
