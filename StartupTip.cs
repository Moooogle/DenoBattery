using System.Runtime.InteropServices;

namespace DenoBattery;

sealed class StartupTip : IDisposable
{
    private const string ClassName = "DenoBattery.StartupTip";
    private const int Width = 260;
    private const int Height = 40;
    private const int ScreenMargin = 12;
    private readonly WindowProc callback;
    private nint window;
    private bool registered;
    private string text = "";
    private bool light;

    public StartupTip() => callback = OnMessage;

    public bool Show(nint owner, string message, bool lightTheme)
    {
        if (!SystemParametersInfoW(0x0030, 0, out var workArea, 0)) // SPI_GETWORKAREA
            return false;

        if (window == 0)
        {
            nint module = GetModuleHandleW(null);
            var windowClass = new WindowClass { Instance = module, Callback = callback, Name = ClassName };
            // The popup lacks an activation target and stays out of the task switcher.
            registered = registered || RegisterClassW(ref windowClass) != 0;
            if (!registered)
                return false;
            const uint extended = 0x08000000 | 0x00000080 | 0x00000008;
            window = CreateWindowExW(extended, ClassName, "", 0x80000000,
                0, 0, Width, Height, owner, 0, module, 0);
            if (window == 0)
                return false;
            nint shape = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, 14, 14);
            if (shape != 0 && SetWindowRgn(window, shape, false) == 0)
                DeleteObject(shape);
        }

        text = message;
        light = lightTheme;
        InvalidateRect(window, 0, false);
        return SetWindowPos(window, -1, workArea.Right - Width - ScreenMargin,
            workArea.Bottom - Height - ScreenMargin, Width, Height, 0x0010 | 0x0040);
    }

    public void Hide()
    {
        if (window != 0)
            ShowWindow(window, 0);
    }

    public void Dispose()
    {
        if (window != 0)
        {
            DestroyWindow(window);
            window = 0;
        }
    }

    private nint OnMessage(nint handle, uint message, nuint wParam, nint lParam)
    {
        if (message == 0x0084) // WM_NCHITTEST: let clicks through to the desktop.
            return -1;
        if (message != 0x000f) // WM_PAINT
            return DefWindowProcW(handle, message, wParam, lParam);

        nint dc = BeginPaint(handle, out var paint);
        var bounds = new Rect { Right = Width, Bottom = Height };
        nint brush = CreateSolidBrush(light ? 0x00F7F6F3U : 0x002A2723U);
        FillRect(dc, ref bounds, brush);
        DeleteObject(brush);
        SetBkMode(dc, 1);
        SetTextColor(dc, light ? 0x002A2723U : 0x00FAF8F5U);
        nint font = CreateFontW(-16, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
        nint previousFont = font != 0 ? SelectObject(dc, font) : 0;
        bounds.Left = 14;
        bounds.Right -= 14;
        DrawTextW(dc, text, -1, ref bounds, 0x0004 | 0x0020 | 0x0800 | 0x8000);
        if (previousFont != 0)
            SelectObject(dc, previousFont);
        if (font != 0)
            DeleteObject(font);
        EndPaint(handle, ref paint);
        return 0;
    }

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
    private unsafe struct Paint
    {
        public nint DC;
        public int Erase;
        public Rect Rect;
        public int Restore, Update;
        private fixed byte Reserved[32];
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SystemParametersInfoW(uint action, uint parameter, out Rect rect, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern ushort RegisterClassW(ref WindowClass windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint extendedStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint window, nint region, bool redraw);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(nint window, nint rect, bool erase);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint DefWindowProcW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint BeginPaint(nint window, out Paint paint);
    [DllImport("user32.dll")] private static extern bool EndPaint(nint window, ref Paint paint);
    [DllImport("user32.dll")] private static extern int FillRect(nint dc, ref Rect rect, nint brush);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DrawTextW(nint dc, string text, int length, ref Rect rect, uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int x1, int y1, int x2, int y2, int ellipseX, int ellipseY);
    [DllImport("gdi32.dll")] private static extern nint CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint handle);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(nint dc, uint color);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateFontW(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeout, uint charset, uint outPrecision, uint clipPrecision,
        uint quality, uint pitchAndFamily, string face);
}
