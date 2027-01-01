using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DenoBattery;

enum LaunchStage { Startup, Instance, Activate, Graphics, Window, Running }

static partial class LaunchDiagnostics
{
    public static Language Language;
    public static LaunchStage Stage;
    private static int reporting;

    private static readonly string[] RequiredFiles = ["SkiaSharp.dll", "libSkiaSharp.dll", "System.Memory.dll",
        "System.Buffers.dll", "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll"];

    internal static string ErrorCode(LaunchStage stage,Exception error)
    {
        var cause = error.GetBaseException();
        string code = $"{stage} 0x{cause.HResult:X8}";
        if (stage != LaunchStage.Graphics || cause is not FileNotFoundException missing) return code;
        // Never persist exception text, paths or arbitrary file names in the feedback summary.
        string category = missing.FileName switch
        {
            "SkiaSharp.dll" when missing.Message == string.Join(", ", RequiredFiles) => "Bundle",
            "SkiaSharp.dll" => "Renderer",
            "libSkiaSharp.dll" => "Native",
            string file when RequiredFiles.Contains(file) => "Runtime",
            _ => "Other"
        };
        return $"{code} {category} {typeof(LaunchDiagnostics).Assembly.ManifestModule.ModuleVersionId:N}";
    }

    internal static void CheckFiles(string directory)
    {
        var missing = RequiredFiles.Where(name => !File.Exists(Path.Combine(directory, name))).ToArray();
        if (missing.Length > 0)
            throw new FileNotFoundException(string.Join(", ", missing), missing[0]);
    }

    internal static bool IsStartupFile(string name) =>
        name==PortableUpdate.Exe+".config" || RequiredFiles.Contains(name);

    internal static string Describe(LaunchStage stage, Exception error, bool en)
    {
        if (stage == LaunchStage.Activate)
            return en ? "Another copy of Deno is running but its panel could not be shown. Quit Deno from the tray or end DenoBattery.exe in Task Manager, then try again."
                : "电乃已在运行，但没能显示面板。请从托盘退出电乃，或在任务管理器中结束 DenoBattery.exe，再重新打开。";
        var cause = error.GetBaseException();
        if (cause is FileNotFoundException or FileLoadException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            return en ? "A required file is missing or could not be loaded. Extract the entire Windows x64 ZIP to a new folder, then run DenoBattery.exe there."
                : "程序文件缺失或无法加载。请把 Windows x64 压缩包完整解压到新文件夹，再从里面打开 DenoBattery.exe。";
        return stage switch
        {
            LaunchStage.Graphics => en ? "Could not initialize graphics or load the artwork." : "无法初始化图形组件或加载人物资源。",
            LaunchStage.Window => en ? "Could not create or display the desktop panel." : "无法创建或显示桌面面板。",
            LaunchStage.Running => en ? "Deno encountered an error and needs to close." : "电乃运行时出现错误，需要退出。",
            _ => en ? "Deno could not initialize." : "电乃初始化失败。"
        };
    }

    internal static string? Save(string directory, LaunchStage stage, Exception error)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, "startup.log");
            var assembly = typeof(LaunchDiagnostics).Assembly;
            string details = $"{DateTimeOffset.Now:O}  Deno {assembly.ManifestModule.ModuleVersionId}\r\n" +
                $"Stage={stage}  OS={Environment.OSVersion}  CLR={Environment.Version}  x64={Environment.Is64BitProcess}\r\n" +
                $"{error}\r\n";
            File.WriteAllText(file, details, new UTF8Encoding(true));
            try
            {
                File.WriteAllText(Path.Combine(directory, "last-error.txt"),
                    ErrorCode(stage,error));
            }
            catch (Exception) { }
            return file;
        }
        catch (Exception) { return null; } // A failed log write must never suppress the dialog.
    }

    public static void Report(Exception error)
    {
        if (Interlocked.Exchange(ref reporting, 1) != 0) return;
        try { VerificationQueue.Current?.AppEvent("crash",DateTime.UtcNow); } catch (Exception) { }
        var ui = UiText.For(Language);
        bool en = ui.English;
        var cause = error.GetBaseException();
        string code = cause is Win32Exception win ? $"Win32 {win.NativeErrorCode}" : $"0x{cause.HResult:X8}";
        string message = Describe(Stage, error, en) + $"\n\n{Stage} · {cause.GetType().Name} ({code})\n{cause.Message}";
        string? file = null;
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (local.Length != 0) file = Save(Path.Combine(local, "DenoBattery"), Stage, error);
            file ??= Save(Path.Combine(Path.GetTempPath(), "DenoBattery"), Stage, error);
        }
        catch (Exception) { }
        if (file != null)
            message += en ? $"\n\nLog saved to {file}\nOpen the log now?" : $"\n\n日志已保存到 {file}\n现在打开日志吗？";
        else
            message += en ? "\n\nCould not save the log. Please take a screenshot." : "\n\n日志写入失败，请截图保留错误信息。";
        string title = Stage == LaunchStage.Running ? ui.App : ui.LaunchError;
        // MB_SETFOREGROUND | MB_ICONERROR, with Yes/No only if there is a report to show.
        if (MessageBoxW(0, message, title, file == null ? 0x10010u : 0x10014u) == 6 && file != null)
        {
            try { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), $"\"{file}\""); }
            catch (Exception) { MessageBoxW(0, file, title, 0x10010); }
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);
}
