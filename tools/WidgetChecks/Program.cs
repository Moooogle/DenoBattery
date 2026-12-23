using DenoBattery;
using System.Reflection;
using SkiaSharp;

static void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    Console.WriteLine($"PASS  {name}");
}

if (args is ["--online-update", var site, var sourceVersion])
{
    UpdateChecks.Online(site, sourceVersion, Check);
    return;
}
if (args is ["--usb-ids"])
{
    foreach (var id in UsbProfiles.Codes)
        Console.WriteLine(UsbProfiles.Identify(@"HID\VID_" + id.Replace(":", "&PID_") + "&MI_03"));
    return;
}
if (args is ["--landing", var landingDir])
{
    Directory.CreateDirectory(landingDir);
    foreach (var (code, language) in new[] { ("zh", Language.Chinese), ("en", Language.English) })
    {
        // Keep marketing examples generic without changing the app's device names.
        BatteryDevice[] last = [];
        foreach (var mood in new[] { Mood.Normal, Mood.Low, Mood.Recovered })
        {
            var samples = WidgetState.Demo((int)mood).Select(d => d with { Name = "" }).ToArray();
            var state = WidgetState.From(samples, last);
            Check(state.Mood == mood, $"{code} {mood}");
            foreach (bool panel in new[] { false, true })
            {
                using var frame = WidgetArtwork.Render(state, false, false, scale: 3,
                    panelOnly: panel, ui: UiText.For(language));
                using var webp = frame.Encode(SKEncodedImageFormat.Webp, 94);
                string name = $"{code}-{mood}" + (panel ? "-panel" : "") + ".webp";
                File.WriteAllBytes(Path.Combine(landingDir, name), webp.ToArray());
            }
            last = samples;
        }
    }
    return;
}
UsbChecks.Run(Check);
InputChecks.Run(Check);
GamepadChecks.Run(Check);
FeedbackChecks.Run(Check);
UpdateChecks.Run(Check);
var scratch = Directory.CreateTempSubdirectory("DenoLaunch-");
try
{
    try
    {
        LaunchDiagnostics.CheckFiles(scratch.FullName);
        throw new InvalidOperationException("Empty folder accepted");
    }
    catch (FileNotFoundException error)
    {
        Check(error.Message.Contains("libSkiaSharp.dll") && error.Message.Contains("System.Memory.dll") &&
              LaunchDiagnostics.Describe(LaunchStage.Graphics, error, false).Contains("完整解压"),
              "未解压依赖时列出缺少的文件和修复步骤");
    }
    var nested = new TypeInitializationException("Surface", new DllNotFoundException("libSkiaSharp"));
    Check(LaunchDiagnostics.Describe(LaunchStage.Graphics, nested, true).Contains("Extract") &&
          LaunchDiagnostics.Describe(LaunchStage.Activate, new TimeoutException(), false).Contains("任务管理器") &&
          LaunchDiagnostics.Describe(LaunchStage.Window, new InvalidOperationException(), false).Contains("面板"),
          "区分图形库无法加载、旧实例无响应和窗口显示失败");
    var log = LaunchDiagnostics.Save(scratch.FullName, LaunchStage.Graphics, nested);
    string report = File.ReadAllText(log!);
    Check(report.Contains("Stage=Graphics") && report.Contains("libSkiaSharp") && report.Contains("DllNotFoundException"),
          "启动日志保留失败阶段和内部异常");
    Check(LaunchDiagnostics.Save(log!, LaunchStage.Window, nested) == null, "无法写日志时仍返回弹窗流程");
}
finally { scratch.Delete(true); }
var assembly = Assembly.Load("DenoBattery");
if (args is ["--cache-idle"])
{
    using var original = SKBitmap.Decode(assembly.GetManifestResourceStream("deno-normal.png")!);
    using var texture = original.Resize(new SKImageInfo(418,418,SKColorType.Bgra8888,SKAlphaType.Premul), SKFilterQuality.High);
    File.WriteAllBytes("assets/idle.bgra", texture.Bytes);
    return;
}
using (var original = SKBitmap.Decode(assembly.GetManifestResourceStream("deno-normal.png")!))
using (var resized = original.Resize(new SKImageInfo(418,418,SKColorType.Bgra8888,SKAlphaType.Premul), SKFilterQuality.High))
using (var cache = assembly.GetManifestResourceStream("Idle.bgra")!)
{
    byte[] pixels = new byte[resized.ByteCount];
    cache.ReadExactly(pixels);
    Check(cache.Length == pixels.Length && pixels.SequenceEqual(resized.Bytes), "精简包待机纹理逐像素一致");
}
if (args is ["--cache-portraits", var folder])
{
    Directory.CreateDirectory(folder);
    const int size = WidgetArtwork.PortraitSize;
    foreach (var mood in Enum.GetValues<Mood>())
    {
        string name = $"deno-{mood.ToString().ToLowerInvariant()}";
        using var source = assembly.GetManifestResourceStream(name + ".png");
        using var original = SKBitmap.Decode(source!);
        using var texture = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(texture);
        canvas.Clear(SKColors.Transparent);
        WidgetArtwork.DrawPortrait(canvas, original, 0, 0);
        canvas.Flush();
        using var scene = new SKBitmap(WidgetArtwork.Width, WidgetArtwork.HeightFor(WidgetState.Empty), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var panel = new SKCanvas(scene);
        byte[] Frame(SKBitmap portrait)
        {
            panel.Clear(new SKColor(0xFF5656A8));
            WidgetArtwork.DrawPortrait(panel, portrait, 204, 4);
            panel.Flush();
            return scene.Bytes;
        }
        byte[] reference = Frame(original);
        byte[] compactFrame = Frame(texture);
        int delta = reference.Zip(compactFrame, (a,b) => Math.Abs(a-b)).Max();
        Check(delta <= 1, $"原图与缓存的最大通道差值为 {delta} · {mood}");
        File.WriteAllBytes(Path.Combine(folder, name + ".bgra"), texture.Bytes);
    }
}
BatteryDevice[] before = [];
foreach (var mood in Enum.GetValues<Mood>())
{
    var next = WidgetState.Demo((int)mood);
    var state = WidgetState.From(next, before);
    Check(state.Mood == mood && state.Rows.Length == 3, $"演示 · {mood}");
    using var art = WidgetArtwork.Render(state, false, false);
    Check(art.GetPixel(0,0).Alpha == 0 && art.GetPixel(120,24).Alpha == 0 &&
          art.GetPixel(284,35).Alpha > 240 && art.GetPixel(138,250).Alpha == 255 &&
          art.GetPixel(280,159).Red > 150, $"破框透明区、人物、面板及前臂 · {mood}");
    Check((art.GetPixel(190,183).Red > art.GetPixel(190,183).Blue) == (mood == Mood.Low), $"低电量色 · {mood}");
    using var png = assembly.GetManifestResourceStream($"deno-{mood.ToString().ToLowerInvariant()}.png");
    Span<byte> header = new byte[26];
    png!.ReadExactly(header);
    Check(header.Slice(1, 3).SequenceEqual("PNG"u8) && header[25] == 6, $"内嵌 RGBA · {mood}");
    before = next;
}
var mouse = new BatteryDevice("a", "Mouse", DeviceKind.Mouse, 0);
var low = mouse with { Percent = 20 };
var full = mouse with { Percent = 100 };
var keyboard = new BatteryDevice("k", "Keyboard", DeviceKind.Keyboard, 85);
Check(WidgetState.From([mouse], []).Mood == Mood.Low, "零电量");
Check(WidgetState.From([low], []).Mood == Mood.Low, "低电量边界");
Check(WidgetState.From([full], [low]).Mood == Mood.Recovered, "同设备恢复");
Check(WidgetState.From([full], [full]).Mood == Mood.Normal, "恢复仅出现一轮");
Check(WidgetState.From([keyboard], [low]).Mood == Mood.Normal, "移除低电设备不触发恢复");
Check(WidgetState.From([mouse with { Percent = null }], [full]).Mood == Mood.Unknown, "读取失败");
Check(WidgetState.Empty.Rows.All(r => r.Percent == null), "空设备");
var pair = WidgetState.From([full, keyboard], []);
var headset = new BatteryDevice("h", "无线耳机", DeviceKind.Earbuds, null);
var headsetLow = headset with { Percent = 10 };
var trio = WidgetState.From([full, keyboard, headset], []);
Check(WidgetState.Empty.Rows.Length == 2 && WidgetState.Empty.OnlineCount == 0, "启动时无耳机占位或虚假在线数");
Check(pair.Rows.Length == 2 && pair.OnlineCount == 2 && pair.Rows.All(r => r.Kind != DeviceKind.Earbuds), "未连接耳机时只显示鼠标和键盘");
Check(trio.Rows is [_, _, { Kind: DeviceKind.Earbuds, Percent: null }] && trio.OnlineCount == 3, "已连接但无读数的耳机仍显示");
Check(WidgetState.From([full,keyboard,headsetLow], []).Mood == Mood.Low, "耳机低电量");
var disconnected = WidgetState.From([full,keyboard], [full,keyboard,headsetLow]);
Check(disconnected.Rows.Length == 2 && disconnected.Mood == Mood.Normal, "耳机断开后收起且不误报恢复");
using var compact = WidgetArtwork.Render(pair, false, false);
using var expanded = WidgetArtwork.Render(trio, false, false);
Check(compact.Height == 259 && expanded.Height == 293 &&
      compact.Width == expanded.Width && compact.GetPixel(180,257).Alpha < 10 &&
      expanded.GetPixel(180,257).Alpha == 255, "耳机行实际增减 34 像素");
Check(Enumerable.Range(181,4).Concat(Enumerable.Range(215,4)).All(y => Enumerable.Range(190,84).All(x =>
      compact.GetPixel(x,y) == expanded.GetPixel(x,y))), "增减耳机行时鼠标和键盘电量条位置一致");
Check(Enumerable.Range(173,20).Where(y => compact.GetPixel(210,y).Green < 200).SequenceEqual([181,182,183,184])
      && compact.GetPixel(190,183) != compact.GetPixel(290,183), "圆角电量条仅 4 像素高，左右渐变");
using var emptyBar = WidgetArtwork.Render(WidgetState.From([mouse], []), false, false);
Check(Enumerable.Range(186,106).All(x => emptyBar.GetPixel(x,183).Red >= 232)
      && compact.GetPixel(290,183).Green < 160, "0% 无色块，100% 填满轨道");
Check(HeadsetReader.IsHeadset(0x240404,true) && HeadsetReader.IsHeadset(0x240418,true)
    && HeadsetReader.IsHeadset(0x240408,true), "蓝牙耳机类别");
Check(!HeadsetReader.IsHeadset(0x240418,false) && !HeadsetReader.IsHeadset(0x240414,true)
    && !HeadsetReader.IsHeadset(0x240420,true), "排除离线耳机、音箱和车载音响");
Check(System.Runtime.InteropServices.Marshal.SizeOf<HeadsetReader.Device>() == 560 &&
      System.Runtime.InteropServices.Marshal.OffsetOf<HeadsetReader.Device>("Name") == 64 &&
      System.Runtime.InteropServices.Marshal.OffsetOf<HeadsetReader.Search>("Radio") == 32 &&
      System.Runtime.InteropServices.Marshal.SizeOf<HeadsetReader.Search>() == 40, "Windows x64 蓝牙结构布局");
var many = WidgetState.From([full, keyboard, low with { Id = "b" }], []);
Check(many.Rows.Length == 2 && many.Rows[0].Percent == 20 && many.OnlineCount == 3, "同类设备折叠显示并统计在线数");
var overlong = full with { Name = "无线鼠标 ATK Zero 8K Multi-Mode Wireless Mouse" };
using var longLabel = WidgetArtwork.Render(WidgetState.From([overlong], []), false, false);
using var shortLabel = WidgetArtwork.Render(WidgetState.From([full], []), false, false);
Check(Enumerable.Range(171,24).All(y => Enumerable.Range(176,180).All(x =>
      longLabel.GetPixel(x,y) == shortLabel.GetPixel(x,y))), "长设备名不会盖住电量和百分比");

var en = UiText.For(Language.English);
var zh = UiText.For(Language.Chinese);
var chinese = new System.Globalization.CultureInfo("zh-CN");
var english = new System.Globalization.CultureInfo("en-US");
Check(UiText.For(Language.System, chinese) == zh && UiText.For(Language.System, english) == en &&
      UiText.For(Language.System, new System.Globalization.CultureInfo("de-DE")) == en, "系统语言与英文回退");
Check(UiText.For(Language.English, chinese) == en && UiText.For(Language.Chinese, english) == zh, "手动选择优先");
using var changedCount = WidgetArtwork.Render(pair with { OnlineCount = 5 }, false, false);
Check(compact.Bytes.SequenceEqual(changedCount.Bytes) && en.Demo == "Demo" && zh.Demo == "演示",
    "在线数不影响面板，保留演示标记");
var sample = WidgetState.Demo(0);
Check(en.DeviceName(sample[1]) == "Keyboard" && zh.DeviceName(sample[1]) == "键盘" &&
      en.DeviceName(sample[2]) == "Headset" && en.DeviceName(WidgetState.Empty.Rows[0]) == "Mouse", "切换占位名和演示名称");
Check(en.DeviceName(headset) == headset.Name && zh.DeviceName(full) == full.Name, "硬件名称原样保留");
Check(en.Description(mouse, 50) == "Mouse · 0%" &&
      en.Description(headset) == "无线耳机 · Battery unknown" &&
      en.Description(sample[1] with { Percent = null }, 25) == "Keyboard · Last reading: 25%", "英文读数、未知和历史值");
Check(en.Visibility(true) == "Hide panel" && en.Visibility(false) == "Show panel" &&
      en.Tip(true) == "Deno · Demo" && en.Refresh(false) == "Refresh batteries", "托盘菜单和提示");
Check(en.Exit == "Quit Deno" && zh.Exit == "退出电乃", "中英文退出菜单文案");
foreach (var mood in Enum.GetValues<Mood>())
{
    var state = WidgetState.From(WidgetState.Demo((int)mood), WidgetState.Demo(1));
    using var englishArt = WidgetArtwork.Render(state, true, false, ui: en);
    using var chineseArt = WidgetArtwork.Render(state, true, false, ui: zh);
    Check(englishArt.Height == chineseArt.Height &&
          Enumerable.Range(80, 28).Any(y => Enumerable.Range(32, 140).Any(x =>
              englishArt.GetPixel(x,y) != chineseArt.GetPixel(x,y))) &&
          Enumerable.Range(10, 150).All(y => Enumerable.Range(210, 150).All(x =>
              englishArt.GetPixel(x,y) == chineseArt.GetPixel(x,y))), $"切换语言保留人物位置和表情 · {mood}");
}
using var enLong = WidgetArtwork.Render(WidgetState.From([overlong], []), false, false, ui: en);
using var enShort = WidgetArtwork.Render(WidgetState.From([full], []), false, false, ui: en);
Check(enLong.Height == 259 && Enumerable.Range(171,24).All(y => Enumerable.Range(176,180).All(x =>
    enLong.GetPixel(x,y) == enShort.GetPixel(x,y))), "英文两行版长设备名与电量列互不遮挡");

var emptyRows = WidgetState.Empty.Rows;
Check(zh.DeviceName(emptyRows[0]) == "鼠标" && zh.DeviceName(emptyRows[1]) == "键盘", "默认名称不猜型号或无线");
var wired = InputChecks.Usb("USB Keyboard", InputFunctions.Keyboard)!;
var flydigi = InputChecks.Usb(InputChecks.Fs68, InputFunctions.Keyboard | InputFunctions.Mouse, mobile: false)!;
var tips = new List<WidgetArtwork.NameTip>();
var usbKeyboard = InputChecks.Usb("Example Multi-Mode Mechanical Gaming Keyboard", InputFunctions.Keyboard)!;
foreach (var ui in new[] { zh, en })
{
    using var wiredPanel = WidgetArtwork.Render(WidgetState.From([full, flydigi], []), false, false, ui: ui, tips: tips);
    using var baseline = WidgetArtwork.Render(WidgetState.From([full, wired], []), false, false, ui: ui);
    int statusStart = Enumerable.Range(220, 124).First(x =>
        Enumerable.Range(206, 22).Any(y => baseline.GetPixel(x,y).Red < 200));
    Check(tips.Count == 0 && Enumerable.Range(262, 28).Any(x =>
          Enumerable.Range(211, 13).Any(y => wiredPanel.GetPixel(x,y).Red < 200)) &&
          Enumerable.Range(201, 32).All(y => Enumerable.Range(statusStart - 9, 357 - statusStart).All(x =>
              wiredPanel.GetPixel(x,y) == baseline.GetPixel(x,y))),
          $"FS68 不省略，名称使用电量条空位且与有线状态留出间距，英文={ui.English}");
    using var wrapped = WidgetArtwork.Render(WidgetState.From([full, usbKeyboard], []), false, false, ui: ui, tips: tips);
    Check(tips.Count == 0 && new[] { 208, 222 }.All(start => Enumerable.Range(start, 5).Any(y =>
          Enumerable.Range(64, 100).Any(x => wrapped.GetPixel(x,y).Red < 200))) &&
          Enumerable.Range(171, 30).All(y => Enumerable.Range(25, 323).All(x =>
              wrapped.GetPixel(x,y) == baseline.GetPixel(x,y))),
          $"较长的 USB 设备名称分两行完整显示，不侵入鼠标行和分隔线，英文={ui.English}");
}
var longKeyboard = keyboard with { Name = "Wireless Mechanical Keyboard" };
using var hoverPanel = WidgetArtwork.Render(WidgetState.From([full, longKeyboard], []), false, false, tips: tips);
Check(tips.Count == 1 && tips[0].Text == longKeyboard.Name && tips[0].Bounds.Right <= 174,
      "有电量条时保持原名称列宽");
var hover = new NameHover();
Check(hover.Update(tips,70,217,0) == null && hover.Update(tips,80,217,399) == null &&
      hover.Update(tips,80,217,400)?.Text == longKeyboard.Name && hover.Update(tips,230,217,450) == null &&
      hover.Update(tips,80,217,900) == null, "悬停 400 毫秒显示全名，移出即收起，重新进入需等待");
using (var canvas = new SKCanvas(hoverPanel))
    WidgetArtwork.DrawNameTip(canvas, tips.Single());
Check(hoverPanel.GetPixel(60,217).Red == 55 && Enumerable.Range(182,165).All(x =>
    hoverPanel.GetPixel(x,183) == compact.GetPixel(x,183)),
    "键盘全名在本行内展开，保留鼠标电量条和读数");
var extraLong = usbKeyboard with { Name = usbKeyboard.Name + " Wireless Bluetooth RGB Limited Edition" };
using var usbPanel = WidgetArtwork.Render(WidgetState.From([full, extraLong], []),
    false, false, ui: en, tips: tips);
using var beforeTip = usbPanel.Copy();
using (var canvas = new SKCanvas(usbPanel))
    WidgetArtwork.DrawNameTip(canvas, tips.Single());
Check(!tips.Single().Inline && usbPanel.GetPixel(60,154) != beforeTip.GetPixel(60,154) &&
      Enumerable.Range(171,60).All(y => Enumerable.Range(28,320).All(x =>
          usbPanel.GetPixel(x,y) == beforeTip.GetPixel(x,y))), "较长的连接状态与悬停全名互不遮挡");
Check(compact.GetPixel(100,200) == new SKColor(0xFFECE9F2) && compact.GetPixel(41,200) == SKColors.White &&
      compact.GetPixel(210,217).Blue > compact.GetPixel(210,217).Red, "浅色设备卡使用缩进分隔线和薰衣草紫电量条");
foreach (var kind in Enum.GetValues<DeviceKind>())
{
    using var tile = new SKBitmap(34,34,SKColorType.Bgra8888,SKAlphaType.Premul);
    using var canvas = new SKCanvas(tile);
    SKColor[] Sticker(bool warning)
    {
        canvas.Clear(SKColors.Transparent);
        DeviceStickers.Draw(canvas, kind, 17, 17, warning);
        canvas.Flush();
        return tile.Pixels;
    }
    var normal = Sticker(false);
    var warning = Sticker(true);
    Check(normal.Count(p => p.Alpha > 240) > 270 &&
          normal.Count(p => p.Alpha > 240 && p.Blue - p.Red > 30) > 40 &&
          normal.Count(p => p.Alpha > 200 && p.Red > 245 && p.Green > 245 && p.Blue > 245) > 15 &&
          normal.Where((p,i) => i % 34 is <= 1 or >= 32 || i / 34 is <= 1 or >= 32).All(p => p.Alpha < 90),
          $"原尺寸贴纸有紫色机身和白色切边，轮廓在行内 · {kind}");
    Check(normal.Where((p,i) => warning[i].Red > p.Red + 20).Count() > 10 &&
          normal.SequenceEqual(Sticker(false)), $"低电量暖色与正常贴纸可独立切换 · {kind}");
}
Check(wired.Connection == Connection.Wired && wired.Percent == null && zh.Description(wired) == "键盘 · 有线" &&
      WidgetState.From([wired], []).OnlineCount == 1, "纯有线键盘在线，不虚构电量");
Check(InputIdentity.AtkPercent([8,0x72,0,0,0,7,1,70]) == 70 &&
      InputIdentity.AtkPercent([8,0x72,0,0,0,7,1,0]) == 0, "有效 ATK 应答与真实 0%");
Check(InputIdentity.AtkPercent([8,0x72,0,0,0,7,1,255]) == null &&
      InputIdentity.AtkPercent([8,0x72,0,0,0,7,2,10]) == null &&
      InputIdentity.AtkPercent([8,0x72,0,0,0,7,1]) == null &&
      InputIdentity.AtkPercent([8,0x72,1,0,0,7,1,0]) == null, "拒绝越界、短包和错误状态，避免空读被当作 0%");
var history = new ReadingHistory();
var atk = new BatteryDevice("atk", "ATK Zero", DeviceKind.Mouse, 70, Connection.Receiver);
var timeout = atk with { Name = "", Percent = null };
Check(history.Merge([timeout, wired], 1)[0].Percent == null && zh.DeviceName(timeout) == "鼠标", "首次超时只识别接收器");
var restarted = new ReadingHistory();
restarted.Restore(timeout, 70, 100);
Check(restarted.Merge([timeout], 100).Single() is { Percent: 70, Online: false, Age: ReadingAge.Historical },
    "重启时同一接收器可以恢复历史值，不假报在线");
restarted.Merge([atk with { Percent = 42 }], 200);
restarted.Restore(timeout, 70, 300);
Check(restarted.Merge([timeout], 300).Single() is { Percent: 42, Age: ReadingAge.Recent },
    "旧缓存不会覆盖本次成功读数");
var ok = history.Merge([atk, wired], 10);
var recent = history.Merge([timeout, wired], 30_010);
var missing = history.Merge([wired], 60_010);
var stale = history.Merge([timeout, wired], 90_010);
Check(recent[0].Percent == 70 && recent[0].Name == atk.Name && WidgetState.From(recent, ok).OnlineCount == 2,
    "短时超时保留型号、电量与在线数");
Check(WidgetState.From(missing, recent).Rows[0].Percent == 70, "整台设备暂时漏枚举仍保留电量");
Check(stale[0].Age == ReadingAge.Historical && stale[0].Percent == 70 &&
      WidgetState.From(stale, missing).OnlineCount == 1 && zh.Description(stale[0]).Contains("上次电量 70%"),
      "重试不重置原始时间，历史电量不冒充在线");
Check(history.Merge([timeout with { Id = "other" }], 91_010).Single().Percent == null,
    "不同接收器不继承旧鼠标电量");
var zero = history.Merge([atk with { Percent = 0 }], 92_010);
Check(zero[0].Percent == 0 && WidgetState.From(zero, stale).Mood == Mood.Low, "真实零电量覆盖缓存");
Check(WidgetState.From(history.Merge([], 192_010), zero).Mood == Mood.Unknown, "过期低电量不报警");
Check(WidgetState.From(history.Merge([atk], 195_010), zero).Mood == Mood.Recovered, "恢复时更新实际电量");

CompactChecks.Run(Check, args is ["--compact"]);

using var character = new Companion();
character.SetMood(Mood.Normal, 0);
Check(character.Advance(500, false) == (ActionClip.Idle,15), "独立时钟推进待机");
character.Pat(600);
Check(character.Advance(1000, false).Clip == ActionClip.Pat &&
      character.Advance(2100, false).Clip == ActionClip.Idle, "摸头一次后回到待机");
Check(character.Advance(91_000, false).Clip == ActionClip.Yawn, "闲置 90 秒打哈欠");
character.SetMood(Mood.Low, 91_100);
Check(character.Advance(91_100, false).Clip == ActionClip.Low &&
      character.Advance(190_000, false).Frame >= 65, "低电量打断哈欠，后续只循环呼吸");
character.SetMood(Mood.Recovered, 191_000);
Check(character.Advance(191_600, false).Clip == ActionClip.Recovered &&
      character.Advance(194_000, false).Clip == ActionClip.Idle, "恢复动作播放后自动回到待机");
character.SetMood(Mood.Unknown, 195_000);
Check(character.Advance(195_500, false).Clip == ActionClip.Curious &&
      character.Advance(199_000, false).Clip == ActionClip.Idle, "无设备仍持续动画");

using (var curious = new Companion())
{
    curious.SetMood(Mood.Unknown, 0);
    Check(curious.Advance(400, true).Clip == ActionClip.Idle, "暂无读数时也能转向指针");
    curious.SetMood(Mood.Low, 500);
    Check(curious.Advance(1200, true).Clip == ActionClip.Low, "指针靠近不会打断低电量提醒");
}
var frameDir = "obj/widget-motion";
Directory.CreateDirectory(frameDir);
using var actor = new Companion();
using var frameImage = new SKBitmap(compact.Info);
using var drawing = new SKCanvas(frameImage);
var example = WidgetState.From(ok, []);
using var background = WidgetArtwork.Render(example, false, false, panelOnly:true);
byte[] RenderAt(long ms, int x = -1000)
{
    drawing.Clear(SKColors.Transparent);
    drawing.DrawBitmap(background, 0, 0);
    actor.Draw(drawing, ms, x, 53);
    drawing.Flush();
    return frameImage.Bytes;
}
actor.SetMood(Mood.Normal,0);
byte[] eyesOpen = RenderAt(0);
Check(!eyesOpen.SequenceEqual(RenderAt(1470)), "眨眼与待机帧不同");

Check(eyesOpen.SequenceEqual(RenderAt(0)), "跨关键帧回退还原首帧");
Check(frameImage.GetPixel(202,0).Alpha == 0 && frameImage.GetPixel(280,38).Alpha > 240,
    "动画透明背景与人物主体");
Check(Enumerable.Range(212,10).All(y=>Enumerable.Range(186,106).All(x=>Math.Abs(frameImage.GetPixel(x,y).Red - frameImage.GetPixel(x,207).Red) <= 3)),
    "有线键盘没有虚线电量条");
Check(!RenderAt(2000,241).SequenceEqual(RenderAt(2040,320)), "跟随指针连续绘制");
using (var still = new IdleRig())
{
    using var face = new SKBitmap(compact.Info);
    using var view = new SKCanvas(face);
    byte[] EyeFrame(int x)
    {
        view.Clear(SKColors.Transparent);
        still.Follow(0, IdleRig.Target(x,59));
        still.Draw(view, 0);
        view.Flush();
        return face.Bytes;
    }
    byte[] neutral=EyeFrame(278);
    still.Follow(33, IdleRig.Target(390,59));
    view.Clear(SKColors.Transparent);
    still.Draw(view,0);
    view.Flush();
    var gaze=face.Bytes;
    Check(Enumerable.Range(49,20).Sum(y=>Enumerable.Range(258,39).Count(x =>
        Math.Abs(neutral[4*(y*376+x)+2]-gaze[4*(y*376+x)+2])>30))>14, "冻结呼吸时双眼区域响应右侧指针");
}
using (var festive = new Companion(WidgetSkin.Christmas))
{
    byte[] Holiday(long ms, int x = -1000)
    {
        drawing.Clear(SKColors.Transparent);
        festive.Draw(drawing, ms, x, 56);
        drawing.Flush();
        var pixels = frameImage.Bytes;
        int red = 0;
        for (int j = 0; j < 164 * 376 * 4; j += 4)
            if (pixels[j+2] > 90 && pixels[j+2] > pixels[j+1] * 1.8 && pixels[j+3] > 180) red++;
        if (red < 1200) throw new InvalidDataException($"Missing Christmas outfit at {ms}");
        return pixels;
    }
    festive.SetMood(Mood.Normal, 0);
    var resting = Holiday(0);
    Check(!resting.SequenceEqual(Holiday(1470)), "圣诞皮肤眨眼和待机");
    Check(!Holiday(1600,230).SequenceEqual(Holiday(1650,345)), "圣诞皮肤跟随指针");
    void PlayAll(ActionClip action, int count, long start)
    {
        byte[]? first = null;
        for (int i=0; i<count; i++)
        {
            long time = start + (i*1000L+29)/30;
            if (festive.Advance(time,false) != (action,i)) throw new InvalidDataException(action.ToString());
            var pixels = Holiday(time);
            first ??= pixels;
            if (i == count/2) Check(!first.SequenceEqual(pixels), $"圣诞动作 {action} 持续播放");
        }
    }
    festive.Pat(2000);
    PlayAll(ActionClip.Pat,39,2000);
    Holiday(3500);
    PlayAll(ActionClip.Yawn,102,93000);
    festive.SetMood(Mood.Low,97000);
    PlayAll(ActionClip.Low,194,97000);
    using var classic = festive.WithSkin(WidgetSkin.Original);
    Check(classic.Advance(104000,false) == festive.Advance(104000,false) &&
          classic.Advance(104000,false).Clip == ActionClip.Low, "换装保留低电量动画及播放进度");
    festive.SetMood(Mood.Recovered,105000);
    PlayAll(ActionClip.Recovered,65,105000);
    festive.SetMood(Mood.Unknown,108000);
    PlayAll(ActionClip.Curious,85,108000);
    Check(UiText.For(Language.English).SkinName(festive.Skin) == "Christmas" &&
        UiText.For(Language.Chinese).SkinName(classic.Skin) == "原版", "皮肤菜单跟随语言");
}
if(args is ["--motion"] or ["--christmas"])
{
    var skin = args[0] == "--christmas" ? WidgetSkin.Christmas : WidgetSkin.Original;
    using var player = new Companion(skin);
    for(int i=0;i<510;i++)
    {
        var row = i switch { <210 => atk, <320 => atk with { Percent = 12 }, <410 => atk,
            <465 => stale[0], _ => atk };
        var mood = i switch { <210 => Mood.Normal, <320 => Mood.Low, <399 => Mood.Recovered,
            <410 => Mood.Normal, <465 => Mood.Unknown, _ => Mood.Normal };
        var state = WidgetState.From([row,wired], []) with { Mood = mood };
        long now = (i * 1000L + 29)/30 + (i>=114 ? 90000 : 0);
        player.SetMood(mood,now);
        if(i==66) player.Pat(now);
        using var bg = WidgetArtwork.Render(state,false,false,panelOnly:true,skin:skin);
        drawing.Clear(SKColors.Transparent);
        drawing.DrawBitmap(bg,0,0);
        player.Draw(drawing,now,i is >10 and <40 ? 242 + (i-10)*2 : -1000,53);
        drawing.Flush();
        using var png=frameImage.Encode(SKEncodedImageFormat.Png,100);
        File.WriteAllBytes(Path.Combine(frameDir,$"{i:D4}.png"),png.ToArray());
    }
}

Check(IdleRig.Target(42,110).X < -.8f && IdleRig.Target(378,45).X > .8f &&
      IdleRig.Target(280,208).Y > .8f && IdleRig.Target(280,-8).Y < -.8f &&
      IdleRig.Target(700,450) == default, "面板和周围响应指针，离开后解除注视");
using (var rig = new IdleRig())
{
    rig.Follow(0, new(1,0));
    Check(rig.Eyes.X > .4f && rig.Head.X > 0 && rig.Head.X < rig.Eyes.X*.3f, "视线先动，头部滞后");
    for(int t=33;t<900;t+=33) rig.Follow(t, new(1,0));
    Check(rig.Head.X > .97f && rig.Head.X <= 1, "持续注视时稳定收敛");
    for(int t=900;t<2600;t+=33) rig.Follow(t, default);
    Check(rig.Head.X < .005f && rig.Eyes.X < .001f, "移开后自然回正");
}
byte[] Pose(int x)
{
    using var a = new Companion();
    a.SetMood(Mood.Normal,0);
    for(int i=0;i<=30;i++)
    {
        drawing.Clear(SKColors.Transparent);
        a.Draw(drawing, i*1000L/30, x, 59);
    }
    drawing.Flush();
    return frameImage.Bytes;
}
var lookLeft = Pose(112);
var lookRight = Pose(392);
Check(lookLeft.AsSpan(144*376*4).SequenceEqual(lookRight.AsSpan(144*376*4)), "左右转头时托住面板的前臂固定");
Check(lookLeft.Take(95*376*4).Zip(lookRight, (a,b) => Math.Abs(a-b)).Count(d => d > 15) > 2500,
    "相同待机时间下，左右转头可见");
if(args is ["--gaze"])
{
    const string gazeFolder="obj/gaze-preview";
    Directory.CreateDirectory(gazeFolder);
    using var live = new Companion();
    live.SetMood(Mood.Normal,0);
    using var cursor = SKPath.ParseSvgPathData("M0 0 L1 18 L5 14 L8 21 L11 19.5 L8 13 L14 13 Z");
    using var brush = new SKPaint { IsAntialias=true, StrokeWidth=2.5f, StrokeJoin=SKStrokeJoin.Round };
    using var output = new SKBitmap(432,background.Height + 41,SKColorType.Bgra8888,SKAlphaType.Premul);
    using var c = new SKCanvas(output);
    (int frame,int x,int y)[] path=[(0,-205,108),(12,-205,108),(36,125,103),(55,161,88),
        (75,241,34),(98,350,33),(121,363,60),(148,302,158),(161,268,184),
        (185,190,64),(203,226,43),(223,295,6),(241,354,92),(265,498,160),(270,565,180),(313,565,180)];
    for(int i=0;i<313;i++)
    {
        int j=Array.FindIndex(path,k=>k.frame>i);
        var p=path[j-1]; var q=path[j];
        float t=(i-p.frame)/(float)(q.frame-p.frame);
        t=t*t*(3-2*t);
        int x=(int)MathF.Round(p.x+t*(q.x-p.x)),y=(int)MathF.Round(p.y+t*(q.y-p.y));
        c.Clear(new SKColor(0xff15182c));
        c.Save();
        c.Translate(28,20);
        c.DrawBitmap(background,0,0);
        live.Draw(c,i*1000L/30,x,y);
        c.Translate(x,y);
        brush.Style=SKPaintStyle.Stroke; brush.Color=SKColors.White; c.DrawPath(cursor,brush);
        brush.Style=SKPaintStyle.Fill; brush.Color=SKColors.Black; c.DrawPath(cursor,brush);
        c.Restore();
        c.Flush();
        using var png = output.Encode(SKEncodedImageFormat.Png,100);
        File.WriteAllBytes(Path.Combine(gazeFolder,$"{i:D4}.png"),png.ToArray());
    }
}

var bt = new BluetoothReadings();
bt.Observe("A", @"BTHLEDEVICE\battery", null, "", 77);
bt.Observe("a", @"BTHLE\DEV_001122334455\instance", DeviceKind.Keyboard, "K1", null);
bt.Observe("B", @"BTHLE\DEV_001122334466\instance", DeviceKind.Mouse, "K1", null);
bt.Observe("C", @"BTHLEDEVICE\battery", null, "", 101);
bt.Observe("C", @"BTHLE\DEV_001122334477\instance", DeviceKind.Keyboard, "K2", null);
bt.Observe("D", @"BTHENUM\DEV_AABBCCDDEEFF\instance", null, "My Buds", null);
bt.Observe("D", @"BTHLEDEVICE\battery", null, "", 0);
bt.Observe("E", @"BTHENUM\DEV_AABBCCDDEE00\instance", null, "My Buds", 25);
var connected = new List<BatteryDevice> { new("headset:AABBCCDDEEFF", "My Buds", DeviceKind.Earbuds, null) };
bt.Apply(connected);
Check(connected.Count == 2 && connected[1] is { Name: "K1", Percent: 77, Kind: DeviceKind.Keyboard },
    "按物理容器合并蓝牙服务与键盘，排除同名设备和越界读数");
Check(connected[0].Percent == 0, "按地址为已连接耳机补电量，保留零值，不添加未连接耳机");

var earHistory = new ReadingHistory();
earHistory.Merge(connected.ToArray(), 0);
var stillConnected = earHistory.Merge([connected[0] with { Percent = null }], 100_000);
Check(stillConnected.Any(d => d.Kind == DeviceKind.Earbuds && d.Online && !d.Live) &&
      !earHistory.Merge([], 101_000).Any(d => d.Kind == DeviceKind.Earbuds),
      "耳机电量过期不影响独立连接状态，断开后收起");

if (args is ["--package", _] or ["--release", _, _])
{
    string directory = args[1];
    LaunchDiagnostics.CheckFiles(directory);
    PackageChecks.Verify(directory, assembly);
    Check(true, "发布 EXE 的 x64 架构、动画资源与托管依赖版本一致");
    if (args.Length == 3) UpdateChecks.Release(directory, args[2], Check);
}
