using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using SkiaSharp;

namespace DenoBattery;

// The layered panel uses HTCAPTION for dragging. Reuse its pointer samples
// so hovering a label needs no child window or change to the drag region.
sealed class NameHover
{
    private int index = -1;
    private long entered;

    public void Reset() => index = -1;

    public WidgetArtwork.NameTip? Update(List<WidgetArtwork.NameTip> tips, int x, int y, long now)
    {
        for (int i = 0; i < tips.Count; i++)
        {
            if (!tips[i].Bounds.Contains(x, y)) continue;
            if (index != i)
            {
                index = i;
                entered = now;
            }
            return now - entered >= 400 ? tips[i] : null;
        }
        Reset();
        return null;
    }
}

[SupportedOSPlatform("windows")]
sealed class WidgetWindow : IDisposable
{
    internal const string ClassName = "DenoBattery.Widget";
    private const string SettingsPath = @"HKEY_CURRENT_USER\Software\DenoBattery";
    private const int Margin = 12;
    public bool Compact { get; private set; }
    private WidgetLayout Layout => new(Compact, state.Rows.Length);
    private int Width => Layout.Width;
    private const uint WsExLayered = 0x00080000, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    private const int HwndBottom = 1;
    private const uint SwpNoActivate = 0x0010, SwpShowWindow = 0x0040;
    private int Height => Layout.Height;
    private readonly bool demo;
    private readonly Action showMenu;
    private readonly WindowProc callback;
    private WidgetState state = WidgetState.Empty;
    private UiText ui;
    private nint window;
    private bool reading = true;
    private Companion companion;
    public WidgetSkin Skin => companion.Skin;
    private SKBitmap? panel;
    private SKSurface? surface;
    private nint dc, bitmap, old, bits;
    private Point? pressed;
    private readonly List<WidgetArtwork.NameTip> tips = [];
    private readonly NameHover hover = new();
    private SKPicture? tooltip;
    private bool moving;
    private const uint AnimationTimer = 1;

    public WidgetWindow(bool demo, Action showMenu, UiText ui, WidgetSkin skin)
    {
        companion = new Companion(skin);
        try { Compact = Registry.GetValue(SettingsPath,"Compact",null) is 1; }
        catch (Exception e) when (LoginStartup.RegistryError(e)) { }
        this.demo = demo;
        this.showMenu = showMenu;
        this.ui = ui;
        callback = OnMessage;
    }

    public bool IsVisible => window != 0 && IsWindowVisible(window);

    public void SetCompact(bool compact)
    {
        if (Compact == compact) return;
        Compact = compact;
        if (window != 0)
        {
            ResizePanel();
            SavePosition();
        }
        Registry.SetValue(SettingsPath,"Compact",compact ? 1 : 0,RegistryValueKind.DWord);
    }

    private void ResizePanel()
    {
        // Capture the old rectangle before UpdateLayeredWindow changes its size.
        var positioned = GetWindowRect(window, out var old);
        Repaint();
        if (positioned) Position(new Point(old.Left,old.Top),false,old.Right-old.Left,old.Bottom-old.Top);
    }

    public void SetSkin(WidgetSkin next)
    {
        if (next == Skin) return;
        var oldActor = companion;
        companion = oldActor.WithSkin(next);
        oldActor.Dispose();
        if (window != 0) Repaint();
    }

    public void Show(bool reset = false)
    {
        if (window == 0)
        {
            nint module = GetModuleHandleW(null);
            var wc = new WindowClass { Instance = module, Callback = callback,
                Name = ClassName, Cursor = LoadCursorW(0, 32512) };
            if (RegisterClassW(ref wc) == 0)
                throw new Win32Exception();
            window = CreateWindowExW(WsExLayered | WsExToolWindow | WsExNoActivate, ClassName, ui.App, 0x80000000,
                0, 0, Width, Height, 0, 0, module, 0);
            if (window == 0)
                throw new Win32Exception();
            Repaint();
        }
        Point? position = null;
        int savedWidth = Width, savedHeight = Height;
        if (!reset)
        {
            try
            {
                if (Registry.GetValue(SettingsPath, "WidgetX", null) is int x &&
                    Registry.GetValue(SettingsPath, "WidgetY", null) is int y)
                {
                    position = new Point(x, y);
                    if (Registry.GetValue(SettingsPath,"WidgetWidth",null) is int w && w is > 0 and <= 376)
                        savedWidth = w;
                    if (Registry.GetValue(SettingsPath,"WidgetHeight",null) is int h && h is > 0 and <= 1000)
                        savedHeight = h;
                }
            }
            catch (Exception e) when (LoginStartup.RegistryError(e)) { }
        }
        Position(position, true, savedWidth, savedHeight);
        if (SetTimer(window, AnimationTimer, 30, 0) == 0) throw new Win32Exception();
        if (reset) SavePosition();
    }

    public void Toggle()
    {
        if (IsVisible) Hide();
        else Show();
    }

    private void Hide()
    {
        ClearTip();
        KillTimer(window, AnimationTimer);
        ShowWindow(window, 0);
    }

    public void SetLanguage(UiText next)
    {
        ui = next;
        if (window == 0) return;
        BatteryTray.SetWindowTextW(window, ui.App);
        Repaint();
    }

    public void Update(WidgetState next)
    {
        if (!reading && state.Mood == next.Mood && state.OnlineCount == next.OnlineCount &&
            state.Rows.SequenceEqual(next.Rows))
            return;
        int previousHeight = Height;
        reading = false;
        state = next;
        companion.SetMood(next.Mood == Mood.Unknown && next.Rows.Any(d => d.ConnectionOnly)
            && !next.Rows.Any(d => !d.Live)
            ? Mood.Normal : next.Mood, DesktopRuntime.Milliseconds);
        if (window == 0) return;
        if (previousHeight != Height) ResizePanel();
        else Repaint();
    }

    private static int Clamp(int n, int min, int max) => Math.Min(max, Math.Max(min, n));

    private void Position(Point? requested, bool show, int oldWidth = 0, int oldHeight = 0)
    {
        if (oldWidth <= 0) oldWidth = Width;
        if (oldHeight <= 0) oldHeight = Height;
        var area = new Rect { Right = GetSystemMetrics(0), Bottom = GetSystemMetrics(1) };
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        var monitor = requested is Point p
            ? MonitorFromPoint(new Point(p.X + oldWidth / 2, p.Y + oldHeight / 2), 2)
            : MonitorFromPoint(default, 1);
        if (GetMonitorInfoW(monitor, ref info)) area = info.Work;
        if (requested is Point previous)
            requested = new Point(
                WidgetLayout.Anchor(previous.X,oldWidth,Width,area.Left,area.Right),
                WidgetLayout.Anchor(previous.Y,oldHeight,Height,area.Top,area.Bottom));
        int x = Clamp(requested?.X ?? area.Right - Width - Margin,
            area.Left, Math.Max(area.Left, area.Right - Width));
        int y = Clamp(requested?.Y ?? area.Top + Margin,
            area.Top, Math.Max(area.Top, area.Bottom - Height));
        // Showing or resizing the panel must keep it behind already-open apps.
        if (!SetWindowPos(window, HwndBottom, x, y, Width, Height, SwpNoActivate | (show ? SwpShowWindow : 0u)) && show)
            throw new Win32Exception();
        if (show && !IsVisible) throw new InvalidOperationException(ClassName);
    }

    private void SavePosition()
    {
        if (!GetWindowRect(window, out var rect)) return;
        try
        {
            Registry.SetValue(SettingsPath, "WidgetX", rect.Left, RegistryValueKind.DWord);
            Registry.SetValue(SettingsPath, "WidgetY", rect.Top, RegistryValueKind.DWord);
            Registry.SetValue(SettingsPath, "WidgetWidth", Width, RegistryValueKind.DWord);
            Registry.SetValue(SettingsPath, "WidgetHeight", Height, RegistryValueKind.DWord);
        }
        catch (Exception e) when (LoginStartup.RegistryError(e)) { }
    }

    private nint OnMessage(nint handle, uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case 0x0021: // WM_MOUSEACTIVATE
                return 3; // MA_NOACTIVATE keeps the click for dragging and patting.
            case 0x0113 when wParam == AnimationTimer:
                if (IsVisible) PaintFrame(initial: false);
                return 0;
            case 0x00A1: // WM_NCLBUTTONDOWN. Defer native dragging on the head until movement.
                if (GetCursorPos(out var down) && GetWindowRect(handle, out var bounds) &&
                    Layout.OnHead(down.X - bounds.Left, down.Y - bounds.Top))
                {
                    pressed = down;
                    SetCapture(handle);
                    return 0;
                }
                break;
            case 0x0200 when pressed is Point anchor:
                if (GetCursorPos(out var point) && (Math.Abs(point.X - anchor.X) >= GetSystemMetrics(68)
                    || Math.Abs(point.Y - anchor.Y) >= GetSystemMetrics(69)))
                {
                    pressed = null;
                    ReleaseCapture();
                    return DefWindowProcW(handle, 0x00A1, 2, (point.X & 0xffff) | (point.Y << 16));
                }
                return 0;
            case 0x0202 when pressed != null:
                pressed = null;
                ReleaseCapture();
                if (Layout.OnHead((short)lParam, (short)(lParam >> 16)))
                    companion.Pat(DesktopRuntime.Milliseconds);
                return 0;
            case 0x0215: // WM_CAPTURECHANGED
                pressed = null;
                break;
            case 0x0084: // HTCAPTION gives us native drag, including escape to cancel.
                return 2;
            case 0x0231: // WM_ENTERSIZEMOVE
                moving = true;
                ClearTip();
                break;
            case 0x0232: // WM_EXITSIZEMOVE
            case 0x007E: // WM_DISPLAYCHANGE
            case 0x001A: // WM_SETTINGCHANGE
                if (message == 0x0232) moving = false;
                if (window != 0 && GetWindowRect(handle, out var rect))
                {
                    Position(new Point(rect.Left, rect.Top), false);
                    if (message == 0x0232) SavePosition();
                }
                return 0;
            case 0x00A4: // WM_NCRBUTTONDOWN
            case 0x00A3: // WM_NCLBUTTONDBLCLK
                return 0;
            case 0x00A5: // WM_NCRBUTTONUP
            case 0x007B: // WM_CONTEXTMENU
                showMenu();
                return 0;
            case 0x0010:
                Hide();
                return 0;
        }
        return DefWindowProcW(handle, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (window != 0) DestroyWindow(window);
        window = 0;
        ReleaseSurface();
        companion.Dispose();
    }

    private void ReleaseSurface()
    {
        ClearTip();
        panel?.Dispose();
        panel = null;
        surface?.Dispose();
        surface = null;
        if (old != 0 && old != -1) SelectObject(dc, old);
        if (bitmap != 0) DeleteObject(bitmap);
        if (dc != 0) DeleteDC(dc);
        dc = bitmap = old = bits = 0;
    }

    // Gradients, text and blur are rasterized only when the readings or language change.
    private void Repaint()
    {
        if (panel?.Height != Height || panel.Width != Width) ReleaseSurface();
        ClearTip();
        panel?.Dispose();
        panel = Compact ? WidgetArtwork.CompactPanel(state,demo,reading,ui,tips,Skin)
            : WidgetArtwork.Render(state, demo, reading, panelOnly: true, ui: ui, tips: tips, skin: Skin);
        if (surface == null)
        {
            var header = new BitmapHeader { Size = 40, Width = Width, Height = -Height, Planes = 1, Bits = 32 };
            dc = CreateCompatibleDC(0);
            if (dc == 0) throw new Win32Exception();
            bitmap = CreateDIBSection(dc, ref header, 0, out bits, 0, 0);
            if (bitmap == 0 || bits == 0) throw new Win32Exception();
            old = SelectObject(dc, bitmap);
            if (old == 0 || old == -1) throw new Win32Exception();
            surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888,
                SKAlphaType.Premul), bits, Width * 4) ?? throw new Win32Exception();
        }
        PaintFrame();
    }

    private void ClearTip()
    {
        hover.Reset();
        tooltip?.Dispose();
        tooltip = null;
    }

    private unsafe void PaintFrame(bool initial = true)
    {
        if (panel == null || surface == null) return;
        int x = -1000, y = -1000;
        if (GetCursorPos(out var pointer) && GetWindowRect(window, out var rect))
            (x, y) = (pointer.X - rect.Left, pointer.Y - rect.Top);
        int bytes = Width * Height * 4;
        Buffer.MemoryCopy((void*)panel.GetPixels(), (void*)bits, bytes, bytes);
        long now = DesktopRuntime.Milliseconds;
        companion.Draw(surface.Canvas, now, Layout, x, y);
        if (tips.Count > 0 && !moving && pressed == null && hover.Update(tips, x, y, now) is { } tip)
        {
            if (tooltip == null)
            {
                using var recorder = new SKPictureRecorder();
                var canvas = recorder.BeginRecording(SKRect.Create(Width, Height));
                if (Compact) WidgetArtwork.CompactTip(canvas,tip,Height);
                else WidgetArtwork.DrawNameTip(canvas, tip);
                tooltip = recorder.EndRecording();
            }
            surface.Canvas.DrawPicture(tooltip);
        }
        else if (tooltip != null)
        {
            tooltip.Dispose();
            tooltip = null;
        }
        surface.Canvas.Flush();
        var size = new Point(Width, Height);
        Point origin = default;
        var blend = new Blend { Alpha = 255, Format = 1 };
        if (!UpdateLayeredWindow(window, 0, 0, ref size, dc, ref origin, 0, ref blend, 2) && initial)
            throw new Win32Exception();
    }

    [DllImport("user32.dll")] private static extern nint SetCapture(nint window);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", SetLastError = true)] private static extern nuint SetTimer(nint window, nuint id, uint ms, nint proc);
    [DllImport("user32.dll")] private static extern bool KillTimer(nint window, nuint id);

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, Bits;
        public uint Compression, ImageSize;
        public int XResolution, YResolution;
        public uint Colors, Important;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blend { public byte Operation, Flags, Alpha, Format; }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateDIBSection(nint dc, ref BitmapHeader header, uint usage,
        out nint bits, nint section, uint offset);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(nint window, nint dst, nint pos, ref Point size,
        nint src, ref Point origin, uint key, ref Blend blend, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public uint Size; public Rect Screen, Work; public uint Flags; }
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint LoadCursorW(nint instance, nint id);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);

    private delegate nint WindowProc(nint window, uint message, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Style;
        public WindowProc Callback;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? MenuName, Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; public Point(int x, int y) => (X, Y) = (x, y); }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern ushort RegisterClassW(ref WindowClass windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint CreateWindowExW(uint extendedStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y,
        int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint DefWindowProcW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint handle);
}
