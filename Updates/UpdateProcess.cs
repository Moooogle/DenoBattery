#if NETFRAMEWORK
using System.Diagnostics;
using System.Windows.Forms;

namespace DenoBattery;

// Start a temporary copy of the current EXE. It uses only Framework assemblies.
// The original tray stays alive until this copy has independently verified and staged every file.
static class UpdateProcess
{
    const int UpdateRejected = 2;
    private static string Work(string root, string id) => Path.Combine(root, ".deno-update-" + id);
    private static string Event(string id) => @"Local\DenoUpdate-" + id;
    private static Process Start(string folder, string args) => Process.Start(new ProcessStartInfo {
        FileName = Path.Combine(folder, PortableUpdate.Exe), WorkingDirectory = folder,
        Arguments = args, UseShellExecute = false
    }) ?? throw new IOException();

    internal static void Prepare(UpdateFeed feed, byte[]? bytes, bool english, CancellationToken token,
        Dictionary<string, byte[]>? changes = null)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        PortableUpdate.CheckDirectory(root);
        string id = Guid.NewGuid().ToString("N"), work = Work(root, id);
        Directory.CreateDirectory(work);
        try
        {
            File.Copy(Path.Combine(root, PortableUpdate.Exe), Path.Combine(work, PortableUpdate.Exe));
            string config = PortableUpdate.Exe + ".config";
            if (File.Exists(Path.Combine(root, config)))
                File.Copy(Path.Combine(root, config), Path.Combine(work, config));
            File.WriteAllBytes(Path.Combine(work, "stable.txt"), feed.Signed);
            if (changes != null) UpdateFeed.Stage(Path.Combine(work, "new"), changes);
            else if (bytes != null)
                File.WriteAllBytes(Path.Combine(work, bytes.Length == feed.size ? "package.zip" : "package.delta"), bytes);
            else throw new ArgumentException();
            token.ThrowIfCancellationRequested();
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Event(id));
            using var accepted = new EventWaitHandle(false, EventResetMode.ManualReset, Event(id) + "-go");
            using var parent = Process.GetCurrentProcess();
            using var helper = Start(work, $"--apply-update {parent.Id} {id} {(english ? "en" : "zh")}");
            try
            {
                for (int i = 0; i < 300 && !helper.HasExited; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (!ready.WaitOne(100)) continue;
                    token.ThrowIfCancellationRequested();
                    accepted.Set();
                    return;
                }
                if (helper.HasExited && helper.ExitCode == UpdateRejected) throw new InvalidDataException();
                throw new IOException();
            }
            catch
            {
                if (!helper.HasExited) { helper.Kill(); helper.WaitForExit(5000); }
                throw;
            }
        }
        catch
        {
            try { Directory.Delete(work, true); } catch { }
            throw;
        }
    }

    internal static int Apply(string pid, string id, bool en)
    {
        var work = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        if (!Guid.TryParseExact(id, "N", out _) || work.Name != ".deno-update-" + id ||
            work.Parent == null || !int.TryParse(pid, out int parentId)) return 1;
        string root = work.Parent.FullName;
        UpdateLog? log = null;
        UpdateFeed feed;
        HashSet<string>? changes = null;
        string folder = Path.Combine(work.FullName, "new");
        try
        {
            using var parent = Process.GetProcessById(parentId);
            if (!string.Equals(parent.MainModule.FileName, Path.Combine(root, PortableUpdate.Exe),
                StringComparison.OrdinalIgnoreCase)) return 1;
            using var ready = EventWaitHandle.OpenExisting(Event(id));
            using var accepted = EventWaitHandle.OpenExisting(Event(id) + "-go");
            string manifest = Path.Combine(work.FullName, "stable.txt");
            if (new FileInfo(manifest).Length > UpdateFeed.MaxFeed) return 1;
            feed = UpdateFeed.Verify(File.ReadAllBytes(manifest));
            if (!feed.Available) return 1;
            log = new UpdateLog(UpdateFeed.Current, feed.Version);
            string archive = Path.Combine(work.FullName, "package.delta");
            bool delta = File.Exists(archive);
            if (!delta) archive = Path.Combine(work.FullName, "package.zip");
            try
            {
                if (!File.Exists(archive))
                    changes = feed.VerifyStaged(root, folder, log);
                else
                {
                    if (new FileInfo(archive).Length != (delta ? feed.ApplicablePatch?.size : feed.size))
                        throw new InvalidDataException();
                    PortableUpdate.Unpack(feed, File.ReadAllBytes(archive), folder, root);
                }
            }
            catch (Exception e) when (delta || !File.Exists(archive))
            {
                log.Write("helper-rejected", error: e);
                return UpdateRejected;
            }
            ready.Set();
            if (!accepted.WaitOne(10000) || !parent.WaitForExit(30000)) throw new TimeoutException();
        }
        catch (Exception e) { log?.Write("helper-failed", error: e); return 1; }

        string T(string zh, string english) => en ? english : zh;
        string title = T("电乃 · 软件更新", "Deno · Software update");
        try
        {
            if (changes != null && !changes.SetEquals(feed.VerifyStaged(root, folder, log)))
                throw new InvalidDataException();
            PortableUpdate.Install(root, work.FullName, () => Launch(root, id), changes);
            log.Write($"installed replaced={changes?.Count ?? PortableUpdate.Files.Length}");
            AllowCleanup(work.FullName);
            return 0;
        }
        catch (Exception error)
        {
            log.Write(error is AggregateException ? "rollback-incomplete" : "install-failed", error: error);
            if (error is not AggregateException)
            {
                try
                {
                    using var previous = Start(root, "--update-restored " + id);
                    log.Write("previous-version-restarted");
                    AllowCleanup(work.FullName);
                    return 1;
                }
                catch { }
            }
            MessageBox.Show(T("自动恢复未完成。请退出电乃，检查备份目录：", "Recovery needs attention. Quit Deno and check the backup folder:") +
                "\r\n" + Path.Combine(work.FullName, "backup"), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    private static void AllowCleanup(string work)
    {
        try { File.WriteAllText(Path.Combine(work, "finished"), "ok"); }
        catch { } // Never roll back a healthy child because temp files could not be removed.
    }

    private static void Launch(string root, string id)
    {
        using var started = new EventWaitHandle(false, EventResetMode.ManualReset, Event(id) + "-started");
        using var child = Start(root, "--update-started " + id);
        for (int i = 0; i < 300 && !child.HasExited; i++)
            if (started.WaitOne(100) && !child.WaitForExit(1500)) return;
        if (!child.HasExited) { child.Kill(); child.WaitForExit(5000); }
        throw new IOException();
    }

    internal static void OnRunning(string[] args, bool en)
    {
        if (args.Length != 2 || args[0] is not ("--update-started" or "--update-restored") ||
            !Guid.TryParseExact(args[1], "N", out _)) return;
        string id = args[1];
        bool restored = args[0] == "--update-restored";
        if (!restored)
        {
            if (!EventWaitHandle.TryOpenExisting(Event(id) + "-started", out var signal)) return;
            using (signal)
            signal.Set();
        }
        _ = Task.Run(() => Cleanup(Work(AppDomain.CurrentDomain.BaseDirectory, id)));
        if (restored)
            MessageBox.Show(en ? "Update failed. Your previous version has been restored." : "更新失败，已恢复到之前的版本。",
                en ? "Deno" : "电乃", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    // Wait until the helper releases its own EXE before touching rollback files.
    private static void Cleanup(string work)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            Thread.Sleep(1000);
            try
            {
                if (!Directory.Exists(work) || (File.GetAttributes(work) & FileAttributes.ReparsePoint) != 0) return;
                if (!File.Exists(Path.Combine(work, "finished"))) continue;
                File.Delete(Path.Combine(work, PortableUpdate.Exe));
                foreach (var name in new[] { "package.zip", "package.delta", "stable.txt", PortableUpdate.Exe + ".config" })
                    File.Delete(Path.Combine(work, name));
                foreach (string sub in new[] { "backup", "new" })
                {
                    var dir = Path.Combine(work, sub);
                    if (!Directory.Exists(dir)) continue;
                    if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return;
                    PortableUpdate.CheckDirectory(dir);
                    foreach (string name in PortableUpdate.Files) File.Delete(Path.Combine(dir, name));
                    Directory.Delete(Path.Combine(dir, "Support"));
                    Directory.Delete(dir);
                }
                File.Delete(Path.Combine(work, "finished"));
                Directory.Delete(work);
                return;
            }
            catch (Exception) { }
        }
    }
}
#endif
