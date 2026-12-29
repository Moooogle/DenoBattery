using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace DenoBattery;

[SupportedOSPlatform("windows")]
sealed class BatteryTray : IDisposable
{
    private const uint TrayCallback = 0x8001;
    private const uint ReadComplete = 0x8002;
    private const uint ShowStatus = 0x8003;
    private const uint ReceiverUpdate = 0x8004;
    private const uint VerifyHeartbeat = 0x8005;
    private const uint RefreshTimer = 1;
    private const uint WmTimer = 0x0113;
    private const uint WmClose = 0x0010;
    private const uint WmDestroy = 0x0002;
    private const uint WmContextMenu = 0x007b;
    private const uint WmLeftButtonUp = 0x0202;
    private const uint WmRightButtonUp = 0x0205;
    private const uint NinSelect = 0x0400;
    private const uint NinKeySelect = 0x0401;
    private const uint UseGuid = 0x20;
    private const uint ShowTip = 0x80;
    private const string WindowClass = "DenoBattery.Tray";
    private const string Preferences = @"HKEY_CURRENT_USER\Software\DenoBattery";
    private const uint LanguageFirst = 10;
    private const uint SkinFirst = 20;
    private const uint StandardSize = 30, CompactSize = 31;
    private Language language;
    private UiText ui;

    private readonly bool demo;
    private readonly WindowProc callback;
    private readonly WidgetWindow widget;
    private int phase;
    private readonly uint taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly TrayEntry iconEntry = new(1, new Guid("e8c04816-7753-477d-a7d4-61bd8d2751ee"));
    private readonly ReadingHistory history = new();
    private const uint RetryTimer = 2, MouseWakeTimer = 3;
    private int misses;
    private bool rescan;
    private Point lastCursor;
    private bool quiet;
    private BatteryDevice[] devices = [];
    private Task<(BatteryDevice[] Devices, string[] Trace)>? pending;
    private string[] lastTrace = ["scan pending"];
    private nint window;
    private string? renderedTip;
    private volatile bool menuOpen;
    private long menuClosedAt = -1000;
#if NETFRAMEWORK
    private UpdateWindow? updates;
#endif

    public BatteryTray(bool demo, Language language)
    {
        this.demo = demo;
        this.language = language;
        ui = UiText.For(language);
        widget = new WidgetWindow(demo, ShowMenu, ui, ReadSkin());
        callback = OnMessage;
    }

    private static WidgetSkin ReadSkin()
    {
        try
        {
            if (Registry.GetValue(Preferences, "Skin", null) is "christmas") return WidgetSkin.Christmas;
        }
        catch (Exception e) when (LoginStartup.RegistryError(e)) { }
        return WidgetSkin.Original;
    }

    private void ChangeSkin(WidgetSkin skin)
    {
        widget.SetSkin(skin);
        try { Registry.SetValue(Preferences, "Skin", skin == WidgetSkin.Christmas ? "christmas" : "original"); }
        catch (Exception e) when (LoginStartup.RegistryError(e))
        {
            MessageBoxW(window, ui.English ? "Couldn’t save the skin. It will apply until you quit Deno."
                : "皮肤设置保存失败，本次运行仍然生效。", ui.App, 0x30);
        }
    }

    public static Language ReadLanguage()
    {
        try
        {
            return Registry.GetValue(Preferences, "Language", null) switch
            {
                "zh" => Language.Chinese,
                "en" => Language.English,
                _ => Language.System
            };
        }
        catch (Exception e) when (LoginStartup.RegistryError(e)) { return Language.System; }
    }

    private void ChangeLanguage(Language next)
    {
        language = next;
        LaunchDiagnostics.Language = next;
        ui = UiText.For(next);
        SetWindowTextW(window, ui.App);
        widget.SetLanguage(ui);
        renderedTip = null; // Replace the tooltip even if the theme did not change.
        Render();
        try
        {
            Registry.SetValue(Preferences, "Language", next switch
            {
                Language.Chinese => "zh", Language.English => "en", _ => "system"
            });
        }
        catch (Exception e) when (LoginStartup.RegistryError(e))
        {
            MessageBoxW(window, ui.SaveError, ui.App, 0x30);
        }
    }

    public static bool RequestExit()
    {
        nint target = FindWindowW(WindowClass, null);
        return target == 0 || PostMessageW(target, WmClose, 0, 0);
    }

    public static void RequestStatus()
    {
        // A second click can arrive before the first instance creates its message window.
        nint target = 0;
        for (int attempt = 0; attempt < 21; attempt++)
        {
            if (attempt != 0) Thread.Sleep(100);
            target = FindWindowW(WindowClass, null);
            if (target != 0) break;
        }
        if (target == 0) throw new TimeoutException("DenoBattery.Tray");
        // SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT. Older builds return zero even on success.
        if (SendMessageTimeoutW(target, ShowStatus, 0, 0, 0x22, 3000, out _) == 0)
        {
            int error = Marshal.GetLastWin32Error();
            if (error != 0) throw new Win32Exception(error);
            throw new TimeoutException("DenoBattery.Tray");
        }
        if (!IsWindowVisible(FindWindowW(WidgetWindow.ClassName, null)))
            throw new InvalidOperationException(WidgetWindow.ClassName);
    }

    public void Run()
    {
        nint module = GetModuleHandleW(null);
        var windowClass = new WndClass { Instance = module, ClassName = WindowClass, Callback = callback };
        if (RegisterClassW(ref windowClass) == 0)
            throw new Win32Exception();

        // A hidden top-level window receives Explorer's TaskbarCreated broadcast.
        window = CreateWindowExW(0, WindowClass, ui.App, 0, 0, 0, 0, 0, 0, 0, module, 0);
        if (window == 0 || SetTimer(window, RefreshTimer, demo ? 4500u : 30_000u, 0) == 0)
            throw new Win32Exception();

        widget.Show();
        if (!demo) DeviceReader.NotificationReady = () => PostMessageW(window,ReceiverUpdate,0,0);
        LaunchDiagnostics.Stage = LaunchStage.Running;
        if (!demo) VerificationQueue.Current?.Run(() => !menuOpen && PostMessageW(window,VerifyHeartbeat,0,0));
        if (!demo && !LoginStartup.Configure())
            StartupError();
        Render();
        Refresh();
#if NETFRAMEWORK
        if (!demo)
        {
            updates = new UpdateWindow();
            UpdateProcess.OnRunning(Environment.GetCommandLineArgs().Skip(1).ToArray(), ui.English);
        }
#endif
        int result;
        while ((result = GetMessageW(out var message, 0, 0, 0)) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
        if (result < 0)
            throw new Win32Exception();
    }

    private nint OnMessage(nint handle, uint message, nuint wParam, nint lParam)
    {
        if (taskbarCreated != 0 && message == taskbarCreated)
        {
            iconEntry.Added = false;
            Render();
            return 0;
        }

        switch (message)
        {
            case VerifyHeartbeat:
                VerificationQueue.Current?.Ack();
                return 0;
            case WmTimer:
                if (wParam == RefreshTimer)
                {
                    Refresh();
#if NETFRAMEWORK
                    if (!menuOpen) updates?.Tick(NotifyUpdate);
#endif
                }
                if (wParam == RetryTimer)
                {
                    KillTimer(handle, RetryTimer);
                    Refresh();
                }
                if (wParam == MouseWakeTimer && GetCursorPos(out var cursor))
                {
                    bool moved = cursor.X != lastCursor.X || cursor.Y != lastCursor.Y;
                    if (moved && quiet) Refresh();
                    quiet = !moved;
                    lastCursor = cursor;
                }
                return 0;
            case 0x0219 when wParam == 7: // DBT_DEVNODES_CHANGED
            case 0x0218 when wParam is 7 or 18: // resume from sleep
                if (message==0x0218) VerificationQueue.Current?.Pause();
                if (!demo) SetTimer(handle, RetryTimer, 750, 0);
                break;
            case ReceiverUpdate:
                if (!demo) Refresh();
                return 0;
            case ReadComplete:
                CompleteRefresh();
                return 0;
            case ShowStatus:
                widget.Show();
                return 0;
            case 0x001a: // WM_SETTINGCHANGE, including light and dark mode.
            case 0x031a: // WM_THEMECHANGED.
                Render();
                break;
            case TrayCallback:
#if NETFRAMEWORK
                if (((uint)lParam & 0xffff) == 0x0405 && !menuOpen) { ShowUpdates(); return 0; }
#endif
                // Handle both version 4 notifications and legacy mouse releases.
                if (((uint)lParam & 0xffff) is WmContextMenu or NinSelect or NinKeySelect
                    or WmLeftButtonUp or WmRightButtonUp)
                    ShowMenu();
                return 0;
            case WmClose:
                DestroyWindow(handle);
                return 0;
            case WmDestroy:
                VerificationQueue.Current?.Stop();
                DeviceReader.NotificationReady = null;
                DeviceReader.RetainNotifications([]);
                widget.Dispose();
                Remove(iconEntry);
                window = 0;
                PostQuitMessage(0);
                return 0;
        }

        return DefWindowProcW(handle, message, wParam, lParam);
    }

    private void Refresh()
    {
        if (pending is not null)
        {
            rescan = true;
            return;
        }
        KillTimer(window, RetryTimer);
        KillTimer(window, MouseWakeTimer);

        nint target = window;
        if (demo)
        {
            ApplyReadings(WidgetState.Demo(phase));
            phase = (phase + 1) % 4;
            return;
        }
        pending = Task.Run(DeviceReader.ReadAsync);
        _ = pending.ContinueWith(_ => PostMessageW(target, ReadComplete, 0, 0),
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void CompleteRefresh()
    {
        if (pending is not { IsCompleted: true } task)
            return;
        pending = null;
        if (task.Status != TaskStatus.RanToCompletion) Debug.WriteLine(task.Exception);
        lastTrace = task.Status == TaskStatus.RanToCompletion ? task.Result.Trace :
            [$"scan failed 0x{task.Exception?.GetBaseException().HResult:X8}"];
        var raw = task.Status == TaskStatus.RanToCompletion ? task.Result.Devices : devices
            .Where(d => d.ConnectionOnly).ToArray();
        long now = DesktopRuntime.Milliseconds;
        ReceiverCache.RestoreOrSave(raw, history, now);
        var next = history.Merge(raw, now);
        var displayed=ApplyReadings(next);
        if (task.Status==TaskStatus.RanToCompletion && VerificationQueue.Current is { } checks)
            checks.Scan(raw,displayed.Rows,now,DateTime.UtcNow);
        bool retry = task.Status != TaskStatus.RanToCompletion || next.Any(d => d.Age != ReadingAge.Current ||
            (d.Connection == Connection.Receiver && d.Percent == null));
        misses = retry ? Math.Min(misses + 1, 3) : 0;
        if (rescan || misses is 1 or 2)
            SetTimer(window, RetryTimer, rescan ? 300u : misses == 1 ? 1500u : 5000u, 0);
        rescan = false;
        // Watch for the first movement after a quiet period, not continuous use.
        if (misses >= 3 && raw.Any(d => d.Kind == DeviceKind.Mouse && d.Connection == Connection.Receiver && d.Percent == null)
            && GetCursorPos(out lastCursor))
        {
            quiet = false;
            SetTimer(window, MouseWakeTimer, 1000, 0);
        }
    }

    private WidgetState ApplyReadings(BatteryDevice[] next)
    {
        var previous = devices;
        devices = next
            .GroupBy(device => device.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First())
            .OrderBy(device => device.Kind)
            .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        var displayed=WidgetState.From(devices, previous);
        widget.Update(displayed);
        Render();
        return displayed;
    }

    private void Render()
    {
        if (window == 0)
            return;

        string tip = ui.Tip(demo);
        if (iconEntry.Added && renderedTip == tip) return;
        // The executable contains the multi-resolution Deno portrait as its first icon.
        int size = GetSystemMetrics(49); // SM_CXSMICON
        nint icon = LoadImageW(GetModuleHandleW(null), 32512, 1, size, size, 0);
        if (icon == 0)
            return;
        try
        {
            var data = IconData(iconEntry);
            data.Flags |= 0x01 | 0x02 | 0x04 | ShowTip;
            data.CallbackMessage = TrayCallback;
            data.Icon = icon;
            data.Tip = tip;
            renderedTip = tip;
            if (!iconEntry.Added || !Shell_NotifyIconW(1, ref data))
            {
                iconEntry.Added = Shell_NotifyIconW(0, ref data);
                if (iconEntry.Added)
                {
                    data.Version = 4;
                    Shell_NotifyIconW(4, ref data);
                }
            }
        }
        finally { DestroyIcon(icon); }
    }

    private void StartupError() =>
        MessageBoxW(window, ui.StartupError, ui.App, 0x30);

#if NETFRAMEWORK
    private bool NotifyUpdate(Version version)
    {
        if (!iconEntry.Added) return false;
        var data = IconData(iconEntry);
        data.Flags |= 0x10;
        data.InfoFlags = 0x91; // NIIF_INFO | NIIF_NOSOUND | NIIF_RESPECT_QUIET_TIME
        data.InfoTitle = ui.English ? $"Deno v{version} is available" : $"电乃发现新版本 v{version}";
        data.Info = ui.English ? "Click to see what’s new." : "点击查看更新内容。";
        return Shell_NotifyIconW(1, ref data);
    }

    private void ShowUpdates()
    {
        try
        {
            if (updates?.Show(ui.English) == true) PostMessageW(window, WmClose, 0, 0);
        }
        catch (Exception)
        {
            MessageBoxW(window, ui.English ? "Could not open updates." : "更新窗口打开失败。", ui.App, 0x30);
        }
    }
#endif

    private void AppendSizeMenu(nint menu)
    {
        nint choices = CreatePopupMenu();
        if (choices == 0) return;
        if (!AppendMenuW(menu, 0x10, (nuint)choices, ui.English ? "Widget size" : "组件大小"))
        {
            DestroyMenu(choices);
            return;
        }
        AppendMenuW(choices, widget.Compact ? 0u : 8u, StandardSize, ui.English ? "Standard" : "标准");
        AppendMenuW(choices, widget.Compact ? 8u : 0u, CompactSize, ui.English ? "Compact" : "紧凑");
    }

    private void AppendSkinMenu(nint menu)
    {
        nint choices = CreatePopupMenu();
        if (choices == 0) return;
        if (!AppendMenuW(menu, 0x10, (nuint)choices, ui.English ? "Skin" : "皮肤"))
        {
            DestroyMenu(choices);
            return;
        }
        foreach (WidgetSkin skin in Enum.GetValues(typeof(WidgetSkin)))
            AppendMenuW(choices, widget.Skin == skin ? 8u : 0u, SkinFirst + (uint)skin, ui.SkinName(skin));
    }

    private void AppendLanguageMenu(nint menu)
    {
        nint choices = CreatePopupMenu();
        if (choices == 0) return;
        // The parent owns a submenu once AppendMenuW succeeds.
        if (!AppendMenuW(menu, 0x10, (nuint)choices, "语言 / Language"))
        {
            DestroyMenu(choices);
            return;
        }
        void Add(Language option, string label) =>
            AppendMenuW(choices, language == option ? 8u : 0u, LanguageFirst + (uint)option, label);
        Add(Language.System, ui.Automatic);
        Add(Language.Chinese, "简体中文");
        Add(Language.English, "English");
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);

    private void ShowMenu()
    {
#if NETFRAMEWORK
        if (updates?.Open == true) return;
#endif
        // A mouse release and a notification selection can belong to the same click.
        if (menuOpen || DesktopRuntime.Milliseconds - menuClosedAt < 200)
            return;

        nint menu = CreatePopupMenu();
        if (menu == 0)
            return;
        menuOpen = true;
        try
        {
            if (devices.Length == 0)
                AppendMenuW(menu, 0x01, 0, ui.Empty);
            foreach (var device in devices)
                AppendMenuW(menu, 0x01, 0, ui.Description(device)
                    .Replace("&", "&&"));
            var onlineIds = devices.Select(device => device.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var device in history.Samples.Where(device => !onlineIds.Contains(device.Id)))
                AppendMenuW(menu, 0x01, 0, ui.Description(device with { Percent = null }, device.Percent)
                    .Replace("&", "&&"));
            AppendMenuW(menu, 0x0800, 0, null);
            AppendMenuW(menu, 0, 3, ui.Visibility(widget.IsVisible));
            AppendSkinMenu(menu);
            AppendSizeMenu(menu);
            AppendMenuW(menu, 0, 4, ui.Reset);
            if (!demo)
                AppendMenuW(menu, LoginStartup.Enabled ? 8u : 0u, 5, ui.Startup);
            AppendLanguageMenu(menu);
            AppendMenuW(menu, 0, 1, ui.Refresh(demo));
#if NETFRAMEWORK
            if (updates != null)
            {
                AppendMenuW(menu, 0x0800, 0, null);
                AppendMenuW(menu, 0, 6, ui.English ? "Feedback and device support…" : "问题反馈与设备适配…");
                AppendMenuW(menu, 0, 7, updates.MenuLabel(ui.English));
            }
#endif
            AppendMenuW(menu, 0x0800, 0, null);
            AppendMenuW(menu, 0, 2, ui.Exit);
            if (!GetCursorPos(out var cursor))
                return;
            SetForegroundWindow(window);
            uint command = TrackPopupMenu(menu, 0x0100 | 0x0002, cursor.X, cursor.Y, 0, window, 0);
            PostMessageW(window, 0, 0, 0);
            if (command >= LanguageFirst && command <= LanguageFirst + (uint)Language.English)
                ChangeLanguage((Language)(command - LanguageFirst));
            if (command >= SkinFirst && command <= SkinFirst + (uint)WidgetSkin.Christmas)
                ChangeSkin((WidgetSkin)(command - SkinFirst));
            if (command is StandardSize or CompactSize)
            {
                try { widget.SetCompact(command == CompactSize); }
                catch (Exception e) when (LoginStartup.RegistryError(e))
                {
                    MessageBoxW(window,ui.English ? "Couldn’t save the widget size. It will apply until you quit Deno."
                        : "组件大小保存失败，本次运行仍然生效。",ui.App,0x30);
                }
            }
            if (command == 3)
                widget.Toggle();
            if (command == 4)
                widget.Show(reset: true);
            if (command == 5 && !demo && !LoginStartup.Configure(!LoginStartup.Enabled))
                StartupError();
            if (command == 1)
                Refresh();
#if NETFRAMEWORK
            if (command == 7) ShowUpdates();
            if (command == 6 && !demo)
            {
                try { FeedbackWindow.Open(ui, () => (devices, lastTrace)); }
                catch (Exception) { MessageBoxW(window, ui.English ? "Could not open feedback." : "反馈窗口打开失败。", ui.App, 0x30); }
            }
#endif
            if (command == 2)
                PostMessageW(window, WmClose, 0, 0);
        }
        finally
        {
            DestroyMenu(menu);
            menuClosedAt = DesktopRuntime.Milliseconds;
            menuOpen = false;
        }
    }

    private NotifyIconData IconData(TrayEntry entry) => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Window = window,
        Id = entry.Id,
        Guid = entry.Guid,
        Flags = UseGuid,
        Tip = "",
        Info = "",
        InfoTitle = ""
    };

    private void Remove(TrayEntry entry)
    {
        if (!entry.Added)
            return;
        var data = IconData(entry);
        Shell_NotifyIconW(2, ref data);
    }

    public void Dispose()
    {
        if (window != 0)
            DestroyWindow(window);
    }

    private sealed class TrayEntry(uint id, Guid guid)
    {
        public uint Id { get; } = id;
        public Guid Guid { get; } = guid;
        public bool Added { get; set; }
    }

    private delegate nint WindowProc(nint window, uint message, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClass
    {
        public uint Style;
        public WindowProc Callback;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? MenuName, ClassName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public Point Point;
        public uint Private;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern ushort RegisterClassW(ref WndClass windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowW(string className, string? title);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nuint wParam, nint lParam,
        uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint CreateWindowExW(uint extendedStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", SetLastError = true)] private static extern nuint SetTimer(nint window, nuint id, uint ms, nint proc);
    [DllImport("user32.dll")] private static extern bool KillTimer(nint window, nuint id);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GetMessageW(out Message message, nint window, uint from, uint to);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Message message);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint DispatchMessageW(ref Message message);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint DefWindowProcW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool PostMessageW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int exitCode);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool Shell_NotifyIconW(uint action, ref NotifyIconData data);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint LoadImageW(nint instance, nint name, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern bool SetWindowTextW(nint window, string text);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool AppendMenuW(nint menu, uint flags, nuint id, string? label);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenu(nint menu, uint flags,
        int x, int y, int reserved, nint window, nint rect);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
}
