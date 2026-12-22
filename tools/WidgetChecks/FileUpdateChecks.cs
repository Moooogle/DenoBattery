using DenoBattery;
using System.Security.Cryptography;

static class FileUpdateChecks
{
    sealed class Source(string site, Func<string, bool> fail) : HttpMessageHandler
    {
        internal readonly List<string> Requests = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(request.RequestUri!.AbsolutePath);
            Requests.Add(name);
            var bytes = File.ReadAllBytes(Path.Combine(site, name));
            if (fail(name)) bytes[0] ^= 1;
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(bytes) });
        }
    }

    internal static void Run(UpdateFeed feed, string site, string reference, Action<bool, string> check)
    {
        var entries = feed.files ?? throw new InvalidDataException();
        check(entries.Length == PortableUpdate.Files.Length && entries.All(f =>
            f.Extract(File.ReadAllBytes(Path.Combine(site, f.Asset(feed.Version))))
                .SequenceEqual(File.ReadAllBytes(Path.Combine(reference, f.name)))),
            "全部单文件修复包与正式 ZIP 内容逐字节一致");
        var patch = feed.Patches.FirstOrDefault();
        if (patch == null) return;
        var previous = Path.Combine("release", "updates-" + patch.from);
        var old = UpdateFeed.Verify(File.ReadAllBytes(Path.Combine(previous, "stable.txt")));
        string Asset(string name) => entries.Single(f => f.name == name).Asset(feed.Version);
        const string doc = "QUICKSTART.txt", extra = "Support/Check-Startup.cmd", reuse = "libSkiaSharp.dll";
        foreach (var scenario in new[] { "normal", "missing", "damaged", "patch-unavailable", "no-patch",
            "fallback", "cancel", "rollback", "staged", "reused" })
        {
            var temp = Directory.CreateTempSubdirectory("DenoRepair-");
            try
            {
                string root = Path.Combine(temp.FullName, "旧版 Deno"), work = Path.Combine(root, "work");
                string folder = Path.Combine(work, "new");
                string Local(string name) => Path.Combine(root, name);
                PortableUpdate.Unpack(old, File.ReadAllBytes(Path.Combine(previous, old.Archive)), root);
                var previousExe = File.ReadAllBytes(Local(PortableUpdate.Exe));
                if (scenario is "missing" or "fallback" or "cancel" or "rollback")
                    File.Delete(Local(doc));
                if (scenario == "damaged")
                {
                    var bytes = File.ReadAllBytes(Local(extra));
                    bytes[^1] ^= 1;
                    File.WriteAllBytes(Local(extra), bytes);
                }
                File.WriteAllText(Local("mine.txt"), "unchanged");
                var source = scenario == "no-patch" ? new Version(1,0,1) : old.Version;
                using var cancel = new CancellationTokenSource();
                var mock = new Source(site, name => {
                    if (scenario == "cancel" && name.EndsWith(".part")) cancel.Cancel();
                    return (scenario == "fallback" && name.EndsWith(".part")) ||
                        (scenario == "patch-unavailable" && name.EndsWith(".delta"));
                });
                using var http = new HttpClient(mock);
                var log = new UpdateLog(source, feed.Version, temp.FullName);
                var requests = mock.Requests;
                bool prepared = false;
                HashSet<string>? changed = null;
                try
                {
                    feed.DownloadAndPrepare(new Progress<UpdateProgress>(), cancel.Token,
                        data => {
                            if (scenario != "fallback") throw new Exception("Unexpected full download");
                            PortableUpdate.Unpack(feed, data, folder);
                            prepared = true;
                        }, http, source, root, changes => {
                            UpdateFeed.Stage(folder, changes);
                            changed = feed.VerifyStaged(root, folder, log);
                            prepared = true;
                        }, log).GetAwaiter().GetResult();
                }
                catch (OperationCanceledException) when (scenario == "cancel") { }
                string text = File.ReadAllText(Path.Combine(temp.FullName, "update.log"));
                if (scenario == "cancel")
                {
                    check(cancel.IsCancellationRequested && !prepared && !requests.Contains(feed.Archive) &&
                        !File.Exists(Local(doc)), "单文件下载取消后不触发完整包或修改原件");
                    continue;
                }
                if (!prepared) throw new Exception(scenario);
                if (scenario is "reused" or "staged")
                {
                    File.AppendAllText(scenario == "staged" ? Path.Combine(folder, PortableUpdate.Exe) : Local(reuse), "x");
                    try { feed.VerifyStaged(root, folder, log); throw new Exception("accepted changed file"); }
                    catch (CryptographicException) { check(true, "安装前拒绝被改写的文件 " + scenario); }
                    continue;
                }
                if (scenario == "rollback")
                {
                    try { PortableUpdate.Install(root, work, () => throw new IOException(), changed); }
                    catch (IOException) { }
                    check(!File.Exists(Local(doc)) && !File.Exists(Path.Combine(work, "backup", reuse)) &&
                        File.ReadAllBytes(Local(PortableUpdate.Exe)).SequenceEqual(previousExe),
                        "局部替换回滚原程序并移除本次新补的文件");
                    continue;
                }
                PortableUpdate.Install(root, work, () => {}, changed);
                check(PortableUpdate.Files.All(name => File.ReadAllBytes(Local(name)).SequenceEqual(
                    File.ReadAllBytes(Path.Combine(reference, name)))) && File.ReadAllText(Local("mine.txt")) == "unchanged" &&
                    !text.Contains(temp.FullName), $"按文件更新结果与整包相同，保留其它文件且日志不含目录 · {scenario}");
                if (scenario != "fallback" && (changed == null || changed.Contains(reuse) ||
                    File.Exists(Path.Combine(work, "backup", reuse)) || requests.Contains(Asset(reuse))))
                    throw new Exception("Replaced an unchanged library");
                switch (scenario)
                {
                    case "normal":
                        check(requests.SequenceEqual([patch.Name(feed.Version)]), "正常更新只下载增量补丁");
                        break;
                    case "damaged":
                    case "missing":
                        var file = scenario == "missing" ? doc : extra;
                        check(requests.SequenceEqual([patch.Name(feed.Version), Asset(file)]) &&
                            text.Contains("repair file=" + file) && text.Contains("source-unusable"),
                            $"补丁之外仅下载异常文件并记录原因 · {file}");
                        break;
                    case "fallback":
                        check(requests.Count(v => v == feed.Archive) == 1 && text.Contains("reason=file-repair-failed") &&
                            text.Contains("CryptographicException") && text.Contains("route=Cloudflare"),
                            "修复包校验失败后下载整包一次，记录文件、线路、原因和错误码");
                        break;
                    default:
                        check(requests.Contains(Asset(PortableUpdate.Exe)) && !requests.Contains(feed.Archive) &&
                            text.Contains("use-files"), $"补丁不可用时只取所需文件 · {scenario}");
                        break;
                }
            }
            finally { temp.Delete(true); }
        }
    }
}
