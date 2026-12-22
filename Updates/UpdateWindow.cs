#if NETFRAMEWORK
using Microsoft.Win32;
using System.Drawing;
using System.Windows.Forms;

namespace DenoBattery;

sealed class UpdateWindow
{
    const string Key = @"HKEY_CURRENT_USER\Software\DenoBattery\Updates";
    internal UpdateFeed? Latest { get; private set; }
    internal bool Open { get; private set; }
    private Task<UpdateFeed>? pending;
    private long last;
    private bool automatic;

    private static object? Read(string name)
    {
        try { return Registry.GetValue(Key, name, null); }
        catch (Exception) { return null; }
    }

    private static bool Save(string name, object value, RegistryValueKind kind)
    {
        try { Registry.SetValue(Key, name, value, kind); return true; }
        catch (Exception) { return false; }
    }

    internal UpdateWindow()
    {
        automatic = Read("Automatic") is not 0;
        last = Read("LastCheckUtc") as long? ?? 0;
        if (Read("Feed") is byte[] bytes)
            try { Latest = UpdateFeed.Verify(bytes); } catch (Exception) { last = 0; }
    }

    internal string MenuLabel(bool en) => Latest is { Available: true } feed
        ? (en ? "Update available" : "发现新版本") + "\tv" + feed.Version
        : (en ? "Check for updates…" : "检查更新…") + "\tv" + UpdateFeed.Current;

    private Task<UpdateFeed> Begin()
    {
        if (pending != null) return pending;
        // Back off for 15 minutes on failure. Only a verified response
        // should suppress automatic checks for an entire day.
        last = DateTime.UtcNow.Ticks - TimeSpan.TicksPerDay + TimeSpan.FromMinutes(15).Ticks;
        Save("LastCheckUtc", last, RegistryValueKind.QWord);
        return pending = Task.Run(() => UpdateFeed.Check(CancellationToken.None));
    }

    private void Remember(UpdateFeed feed)
    {
        last = DateTime.UtcNow.Ticks;
        Save("LastCheckUtc", last, RegistryValueKind.QWord);
        Latest = feed;
        Save("Feed", feed.Signed, RegistryValueKind.Binary);
    }

    private void Seen(UpdateFeed feed) => Save("Seen", feed.Version.ToString(), RegistryValueKind.String);

    internal void Tick(Func<Version, bool> notify)
    {
        if (Open || !automatic) return;
        if (pending == null && UpdateFeed.Due(last, DateTime.UtcNow.Ticks)) _ = Begin();
        if (pending is not { IsCompleted: true } task) return;
        pending = null;
        if (task.Status != TaskStatus.RanToCompletion) { _ = task.Exception; return; }
        var feed = task.Result;
        Remember(feed);
        if (feed.Available && Read("Seen") as string != feed.Version.ToString() && notify(feed.Version)) Seen(feed);
    }

    internal bool Show(bool en)
    {
        if (Open) return false;
        Open = true;
        try { return Dialog(en); }
        finally { Open = false; }
    }

    private bool Dialog(bool en)
    {
        string T(string zh, string english) => en ? english : zh;
        using var font = new Font(en ? "Segoe UI" : "Microsoft YaHei UI", 10);
        using var title = new Font(font.FontFamily, 15, FontStyle.Bold);
        using var window = new Form {
            Text = T("电乃 · 软件更新", "Deno · Software update"), Font = font, BackColor = Color.White,
            ForeColor = Color.FromArgb(51,46,68), FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96,96),
            MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen,
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), ClientSize = new Size(456,364)
        };
        var accent = Color.FromArgb(100,74,174);
        var heading = new Label { Font = title, Left = 22, Top = 18, Width = 414, Height = 36 };
        var version = new Label { ForeColor = accent, Left = 22, Top = 59, Width = 414, Height = 26 };
        var notes = new TextBox { Left = 22, Top = 90, Width = 412, Height = 103, Multiline = true,
            ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(248,246,253),
            AccessibleName = T("更新说明", "Release notes"), TabIndex = 3 };
        var status = new Label { Left = 22, Top = 202, Width = 414, Height = 44, AccessibleRole = AccessibleRole.StatusBar };
        var bar = new ProgressBar { Left = 22, Top = 249, Width = 412, Height = 6, Visible = false };
        var daily = new CheckBox { Left = 22, Top = 264, Width = 412, Height = 26, TabIndex = 2,
            Text = T("每天自动检查更新", "Check for updates daily"), Checked = automatic };
        var close = new Button { Left = 182, Top = 306, Width = 104, Height = 38, TabIndex = 0,
            Text = T("关闭", "Close"), DialogResult = DialogResult.Cancel };
        var viewLog = new LinkLabel { Left = 22, Top = 315, Width = 152, Height = 28, TabIndex = 4,
            LinkColor = accent, Text = T("查看更新日志", "View update log") };
        viewLog.Click += (_,_) => {
            if (!File.Exists(UpdateLog.FilePath))
            {
                status.Text = T("还没有本地更新记录。", "No local updates recorded yet.");
                return;
            }
            try { System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"),
                $"\"{UpdateLog.FilePath}\""); }
            catch (Exception) { status.Text = T("无法打开更新日志。", "Could not open the update log."); }
        };
        var action = new Button { Left = 296, Top = 306, Width = 138, Height = 38, TabIndex = 1,
            BackColor = accent, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Enabled = false };
        daily.Click += (_,_) => {
            if (Save("Automatic", daily.Checked ? 1 : 0, RegistryValueKind.DWord)) automatic = daily.Checked;
            else { daily.Checked = automatic; status.Text = T("无法保存设置。", "Could not save preferences."); }
        };
        bool updating = false, restart = false;
        using var cancel = new CancellationTokenSource();
        UpdateFeed? offer = null;
        string PackageLabel(UpdateFeed feed, bool delta, int repairBytes = 0)
        {
            int bytes = repairBytes > 0 ? repairBytes : delta ? feed.ApplicablePatch!.size : feed.size;
            string size = bytes < 1048576 ? $"{Math.Ceiling(bytes / 1024.0)} KB" : $"{bytes / 1048576.0:F1} MB";
            string kind = repairBytes > 0 ? T("单文件", "File") : delta ? T("增量更新", "Patch") : T("完整包", "Full");
            return $"v{UpdateFeed.Current}  →  v{feed.Version}     ·     {kind} {size}";
        }
        async Task CheckNow()
        {
            heading.Text = T("正在检查更新…", "Checking for updates…");
            version.Text = "v" + UpdateFeed.Current;
            notes.Text = T("只获取版本信息，不上传设备读数或诊断。", "Only release information is requested. Device readings and diagnostics stay local.");
            status.Text = "";
            action.Text = T("重新检查", "Check again");
            action.Enabled = false;
            var task = Begin();
            try
            {
                var feed = await task;
                if (window.IsDisposed) return;
                Remember(feed);
                status.Text = T("版本来源 · ", "Checked via ") + feed.Route;
                notes.Text = (en ? feed.en : feed.zh).Replace("\r\n","\n").Replace("\n","\r\n");
                if (feed.Available)
                {
                    offer = feed;
                    Seen(feed);
                    heading.Text = T("电乃有新版本啦！", "An update is available");
                    version.Text = feed.ApplicablePatch == null && feed.files != null
                        ? $"v{UpdateFeed.Current}  →  v{feed.Version}     ·     " + T("按需下载", "On demand")
                        : PackageLabel(feed, feed.ApplicablePatch != null);
                    status.Text = feed.Route + " · " + T("更新后自动重启，保留设置和面板位置。", "Deno will restart and keep your settings.");
                    action.Text = T("立即更新", "Update now");
                    close.Text = T("稍后再说", "Later");
                }
                else heading.Text = feed.Version > UpdateFeed.Current
                    ? T("新版暂未开放下载", "Download not yet available")
                    : T("已是最新版本", "You’re up to date");
            }
            catch (Exception)
            {
                if (window.IsDisposed) return;
                heading.Text = T("暂时无法检查更新", "Couldn’t check for updates");
                status.Text = T("无法连接更新服务或验证版本信息，请稍后重试。", "Could not connect or verify the release. Try again later.");
            }
            finally
            {
                if (!window.IsDisposed) { action.Enabled = true; pending = null; }
            }
        }
        window.Shown += async (_,_) => await CheckNow();
        window.FormClosing += (_,e) => {
            if (!updating || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            cancel.Cancel();
            close.Enabled = false;
            status.Text = T("正在取消…", "Cancelling…");
        };
        action.Click += async (_,_) => {
            if (offer == null) { await CheckNow(); return; }
            updating = true;
            daily.Enabled = action.Enabled = false;
            close.Text = T("取消", "Cancel");
            bar.Visible = true;
            bar.Value = 0;
            status.Text = T("正在下载…", "Downloading…");
            var log = new UpdateLog(UpdateFeed.Current, offer.Version);
            try
            {
                var progress = new Progress<UpdateProgress>(p => {
                    if (window.IsDisposed || !updating || cancel.IsCancellationRequested) return;
                    if (p.Percent == 0) version.Text = PackageLabel(offer, p.Delta, p.File == null ? 0 : p.Bytes);
                    bar.Value = p.Percent;
                    if (p.File != null)
                    {
                        status.Text = T("正在补齐文件", "Updating file") + $" · {p.Percent}%  ·  {p.Route}\r\n{p.File}";
                        return;
                    }
                    if (p.Percent == 100)
                    {
                        status.Text = p.Delta ? T("正在合成并验证新版…", "Rebuilding and verifying files…")
                            : T("正在验证更新包…", "Verifying the update…");
                        return;
                    }
                    string message = !p.Delta && (offer.ApplicablePatch != null || offer.files != null) ? T("已改用完整包", "Downloading the full package")
                        : T("正在下载", "Downloading");
                    status.Text = $"{message}… {p.Percent}%  ·  {p.Route}";
                });
                await Task.Run(() => offer.DownloadAndPrepare(progress, cancel.Token,
                    data => UpdateProcess.Prepare(offer, data, en, cancel.Token),
                    root: AppDomain.CurrentDomain.BaseDirectory,
                    prepareFiles: changes => UpdateProcess.Prepare(offer, null, en, cancel.Token, changes), log: log));
                restart = true;
            }
            catch (Exception error)
            {
                log.Write(cancel.IsCancellationRequested ? "cancelled" : "update-failed", error: error);
                if (!cancel.IsCancellationRequested)
                {
                    status.Text = T("更新未完成。请检查网络和文件夹写入权限，或稍后重试。", "Update failed. Check your connection and folder permissions, then try again.");
                    action.Text = T("重试", "Retry");
                    close.Text = T("关闭", "Close");
                    daily.Enabled = action.Enabled = true;
                    bar.Visible = false;
                }
            }
            finally { updating = false; }
            if (restart || cancel.IsCancellationRequested) window.Close();
        };
        window.CancelButton = close;
        window.Controls.AddRange([heading, version, notes, status, bar, daily, close, action, viewLog]);
        window.ShowDialog();
        return restart;
    }
}
#endif
