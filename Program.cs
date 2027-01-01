using System.Runtime.CompilerServices;

namespace DenoBattery;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
#if NETFRAMEWORK
        if (args.Length == 4 && args[0] == "--apply-update")
            return UpdateProcess.Apply(args[1], args[2], args[3] == "en");
#endif
        if (!DesktopRuntime.IsWindows) return Run(args);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception error) LaunchDiagnostics.Report(error);
        };
        try { return Run(args); }
        catch (Exception error)
        {
            LaunchDiagnostics.Report(error);
            return 1;
        }
    }

    // Keep the exception handler independent of the widget's assemblies, even during JIT.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run(string[] args)
    {
        #if !NETFRAMEWORK
        if (args is ["--preview-widget", var folder, ..])
        {
            var preview = UiText.For(args.ElementAtOrDefault(2) == "en" ? Language.English : Language.Chinese);
            Directory.CreateDirectory(folder);
            BatteryDevice[] previous = [];
            foreach (var mood in Enum.GetValues<Mood>())
            {
                var devices = WidgetState.Demo((int)mood);
                var state = WidgetState.From(devices, previous);
                Save(mood.ToString(), state);
                Save(mood + "-panel", state, panelOnly: true);
                previous = devices;
            }
            Save("Example", WidgetState.From(WidgetState.Demo(0)[..2], []));
            var fs68 = new PhysicalInput(@"USB\VID_1234&PID_5678\preview");
            fs68.Observe(InputFunctions.Keyboard | InputFunctions.Mouse,
                "Flydigi FS68 Multi-Hall Gaming Keyboard", "", false);
            var wired = WidgetState.From([
                new("mouse", "ATK Zero", DeviceKind.Mouse, 94),
                fs68.Resolve(false)!
            ], []);
            var hero = new PhysicalInput(@"USB\VID_046D&PID_C08B\preview");
            hero.Observe(InputFunctions.Keyboard, "G502 HERO", "", false);
            hero.Observe(InputFunctions.Mouse, "G502 HERO", "", false);
            Save("Laptop", WidgetState.From([hero.Resolve(true)!, InputIdentity.BuiltIn,
                new("headset", "MOMENTUM 4", DeviceKind.Earbuds, 70)], []), scale: 2);
            var da = new PhysicalInput(@"USB\VID_1532&PID_00B6\preview");
            var pro = new PhysicalInput(@"USB\VID_046D&PID_C35B\preview");
            da.Observe(InputFunctions.Mouse | InputFunctions.Keyboard, "Razer DeathAdder V3 Pro", "", false);
            pro.Observe(InputFunctions.Mouse | InputFunctions.Keyboard, "PRO X RAPID", "", false);
            Save("Rapid", WidgetState.From([da.Resolve(false)!, pro.Resolve(false)!], []), scale: 2);
            Save("Wired", wired);
            Save("WiredHover", WidgetState.From([
                wired.Rows[0] with { Name = "ATK Zero 8K Wireless Mouse" }, wired.Rows[1]
            ], []), hover: true);
            Save("NoAudioLow", WidgetState.From(WidgetState.Demo(1)[..2], []));
            var connected = WidgetState.From([..WidgetState.Demo(0)[..2],
                new("headset", "", DeviceKind.Earbuds, null)], []);
            Save("Connected", connected);
            Save("Connected-1x", connected, scale: 1);
            Save("Wired-1x", wired, scale: 1);
            Save("Checking", WidgetState.Empty, reading: true);
            Save("Demo", WidgetState.From(WidgetState.Demo(0), []), demo: true);
            return 0;

            void Save(string file, WidgetState state, bool demo = false, bool panelOnly = false, bool reading = false,
                bool hover = false, int scale = 3)
            {
                var tips = new List<WidgetArtwork.NameTip>();
                using var bitmap = WidgetArtwork.Render(state, demo, reading, scale, panelOnly, preview, tips);
                if (hover)
                {
                    using var canvas = new SkiaSharp.SKCanvas(bitmap);
                    canvas.Scale(scale);
                    WidgetArtwork.DrawNameTip(canvas, tips.Single());
                }
                using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(Path.Combine(folder, file + ".png"), png.ToArray());
            }
        }

        if (args is ["--preview", var path])
        {
            IconPreview.Save(path);
            return 0;
        }

        #endif
        if (!DesktopRuntime.IsWindows)
        {
            Console.Error.WriteLine(UiText.For(Language.System).WindowsOnly);
            return 1;
        }

        if (args.Length == 1 && args[0] == "--check-usb") return UsbDiagnostics.Run();
        if (args.Length == 1 && args[0] == "--quit")
            return BatteryTray.RequestExit() ? 0 : 1;

        LaunchDiagnostics.Language = BatteryTray.ReadLanguage();
        LaunchDiagnostics.Stage = LaunchStage.Instance;
        using var singleInstance = new Mutex(true, @"Local\DenoBattery", out bool first);
        if (!first)
        {
            LaunchDiagnostics.Stage = LaunchStage.Activate;
            BatteryTray.RequestStatus();
            return 0;
        }
        LaunchDiagnostics.Stage = LaunchStage.Graphics;
#if NETFRAMEWORK
        string directory=AppDomain.CurrentDomain.BaseDirectory;
        try { LaunchDiagnostics.CheckFiles(directory); }
        catch (FileNotFoundException error)
        {
            // Only an interrupted normal launch offers repair. Never prompt
            // in the update helper, a diagnostic command or a demo.
            if (args.Length!=0) throw;
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (local.Length!=0) LaunchDiagnostics.Save(Path.Combine(local,"DenoBattery"),LaunchStage.Graphics,error);
            if (!LaunchDiagnostics.RepairDialog(directory,UiText.For(LaunchDiagnostics.Language).English)) return 1;
            LaunchDiagnostics.CheckFiles(directory);
        }
        if (!args.Contains("--demo",StringComparer.Ordinal)) VerificationQueue.Start();
#endif
        return RunTray(args.Contains("--demo", StringComparer.Ordinal));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int RunTray(bool demo)
    {
        using var tray = new BatteryTray(demo, LaunchDiagnostics.Language);
        LaunchDiagnostics.Stage = LaunchStage.Window;
        tray.Run();
        return 0;
    }
}
