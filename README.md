# 电乃 Deno

Windows 桌面常驻电量面板。电乃趴在设备列表上方，随电量变化切换表情。鼠标和键盘各保留一行，耳机和手柄连接时自动展开，断开后收起。键鼠和耳机每类优先显示已知电量最低的一台。点击托盘里的电乃头像可查看其余读数。

## 下载和运行

**[下载最新版 · Windows x64](https://deno-updates-moooogle.pages.dev/download)**　[官网](https://deno-updates-moooogle.pages.dev/) · [GitHub 备用下载](https://github.com/Moooogle/DenoBattery/releases/latest) · [English quick start](QUICKSTART.txt)

中文官网下载会先尝试 GH-Proxy 加速，在浏览器中核对大小和 SHA-256，失败时改用原站。完整解压 ZIP 到可写的新文件夹，双击 `DenoBattery.exe`。请保留同目录的 DLL 和配置文件。电乃使用系统的 .NET Framework 4.8 或 4.8.1。通过 GitHub 下载时，在 Assets 中选择名称以 `win-x64.zip` 结尾的文件。

![电乃在桌面显示鼠标、键盘和耳机的电量](design/ledge/Connected-1x.png)

切换版本或模式前，右键面板或点击托盘里的电乃头像，选择菜单底部的「退出电乃 / Quit Deno」。重复启动只会重新显示当前实例。

右键面板或点击托盘里的电乃头像打开设置菜单。在「语言 / Language」中选择跟随 Windows、简体中文或 English。默认在启动时读取 Windows 显示语言，中文系统使用简体中文，其余使用英语。手动切换立即生效，正式模式和演示模式共用当前用户的语言偏好。设备原名保持不变。

- 双击 `DenoBattery.exe` 用真实数据，每 30 秒刷新，也可右键手动刷新。耳机断开后，下一次刷新会收起整行。首次运行会为当前用户启用登录自启，移除便携版前可在菜单关闭。
- 支持最多四只 [XInput 手柄](https://learn.microsoft.com/windows/win32/api/xinput/nf-xinput-xinputgetbatteryinformation)，按玩家编号分行。系统返回的四档电量直接显示为耗尽、低、中等、充足，前两档触发低电量提醒。有线或没有有效读数时只显示连接状态。
- 双击「Demo.cmd」或运行 `DenoBattery.exe --demo`。面板标明「演示」，始终模拟鼠标、键盘和耳机三台设备，每 4.5 秒轮换正常、低电量、恢复和未知，也可右键选择下一种表情。演示不读取硬件、不设置登录自启。
- 首次在主屏工作区右上角显示。面板留在普通窗口和无边框全屏游戏后面，回到桌面即可查看。拖动后松手保存位置，右键面板或点击托盘可隐藏、显示、复位、刷新和退出。隐藏只针对本次运行。也可运行 `DenoBattery.exe --quit`。
- 已知电量 ≤20% 时电乃闭眼，头边出现低电量图案，对应读数变为珊瑚红。同一设备越过低电量线后眨眼一轮。真实 0% 显示空条。
- 鼠标和键盘先显示通用名称，识别到型号后替换。飞智 FS68 等已确认的有线键鼠显示「有线」，笔记本内置键盘显示「内置」。只确认了 USB 连接时，面板和菜单显示「USB 已连接」。已识别的无线接收器缺少匹配的电量接口时显示「暂不支持读取电量」，已适配的接收器暂无读数时会等待设备响应。有当前电量的设备优先，其次是外接设备、内置键盘，最后是等待响应的接收器或过期读数。
- 同一物理 USB 设备的多个输入接口合并判断。G502 HERO 的宏按键不单列为键盘。接收器按原协议读取，支持多槽的接收器仍分别处理。复合设备的类型存在冲突时保留占位。蓝牙复合设备优先使用 Windows 提供的明确类别。
- 读取失败先保留同一设备的最近读数。正常每 30 秒刷新，短时失败在 1.5 秒和 5 秒后重试，设备变更和系统唤醒后重新检测。接收器持续无响应时，鼠标由静止转为移动也触发重试。距上次成功满 90 秒后，下次刷新标为「上次」，不再算作在线或参与低电提醒。重启时仅为检测到的相同接收器恢复历史电量。当前用户注册表 `Software\DenoBattery\Receivers` 保存接收器路径的哈希和百分比。

## 软件更新

1.0.2 及更早版本需要手动换到最新版一次。从 1.1.0 起，在托盘或面板菜单点击「检查更新」，可查看版本、更新内容和下载大小。正式模式默认每 24 小时自动检查一次，连接失败后 15 分钟重试，更新窗口里可以关闭。发现新版本会尝试发送一次无声托盘通知，菜单也会显示可用版本。演示模式不检查更新。

检查更新时会向 Cloudflare 和 GH-Proxy 请求签名版本清单，必要时直连 GitHub。请求不附带设备读数、反馈内容或设备标识。网络服务仍可看到来源 IP。只有点击「立即更新」才开始下载。安装 1.2.10 后，更新时会复用未变的文件，优先下载匹配的增量补丁，缺失或损坏的文件可单独补齐。没有对应补丁时按需下载有变化的文件。单文件修复失败或不比整包小等情况下才下载完整包。下载过慢或失败时自动尝试其他线路，采用先通过校验的文件。1.1.x 升到新版仍需下载一次完整包。

点击「检查更新」→「查看更新日志」可查阅本机的 `%LOCALAPPDATA%\DenoBattery\update.log`。日志含版本、更新阶段、文件名、线路、下载大小、回退原因和错误码，不自动上传。旧版升级到 1.2.10 的过程仍由旧版负责。

验证通过后由临时进程替换文件并重启。保持目录可写，更新期间勿移动程序。替换失败或新程序未能启动时会尝试恢复原文件。检查设置和缓存位于当前用户注册表 `Software\DenoBattery\Updates`。维护者可查看[更新站点和版本清单发布说明](Updates/README.md)。

## 设备适配与反馈

- 官网首次访问跟随浏览器首选语言，中文使用简体中文，其他语言使用英文。手动切换时保存在当前浏览器。客户端独立跟随 Windows 显示语言。
- 1.1.3 扩展了罗技、雷蛇、赛睿、HyperX、海盗船、ATK、迈从、狼蛛等设备的电量查询。只上报电压或档位的设备，换算值前显示 `~`。部分耳机和键盘会延长查询间隔，避免打断音频或唤醒设备。具体型号、连接方式和限制见[兼容性说明](USB-COMPATIBILITY.md)。

- 1.1.1 增加 8 款雷蛇鼠标专用无线接收器的电量查询，包括 DeathAdder V3 Pro（1532:00B7）、DeathAdder V4 Pro、Viper V2 Pro、Viper V3 Pro、Viper V3 Pro SE、Viper V3 HyperSpeed、Basilisk V3 Pro 和 Basilisk V3 X HyperSpeed。[具体编号和验证范围](USB-COMPATIBILITY.md)以接收器为准。插线和共用 HyperPolling 接收器不启用此查询。PRO X RAPID 仍识别为有线键盘。
- 正式版右键菜单提供「问题反馈与设备适配」。用户可预览、取消附带诊断或复制内容。只有主动发送才会提交反馈。窗口使用最近一次完成的扫描，不触发额外的硬件查询。程序不会自动上传崩溃日志。
- 可选诊断包含版本、系统版本、设备类别、硬件编号、已知产品名、接口和协议结果、面板取舍以及七天内最近一次异常阶段和错误码。未知型号需要在说明里补充。不会附带完整设备路径、原始错误文本、蓝牙地址或序列号。详见[反馈服务](feedback/README.md)。

## 透明人物与面板

两行窗口尺寸为 376 × 259，三行为 376 × 293，含透明边缘。电乃的头发伸出面板上沿，手臂搭在分隔线上。左侧只显示电量状态，演示模式另有标记。设备列表采用白色卡片和淡紫色分隔线，行高 34 像素，电量条高 4 像素。鼠标、键盘和耳机各有一张白边贴纸，低电量时局部换成珊瑚色。查看[原尺寸预览](design/ledge/Connected-1x.png)。有电量条时，名称最多占 110 像素。没有电量条时，名称可延伸到右侧状态文字前 12 像素，最多显示两行。名称仍显示不全时，悬停 0.4 秒即可查看全名。Win32 分层窗口显示 SkiaSharp 绘制的预乘透明度图像。Windows 版由 `IdleRig.cs` 实时驱动待机骨骼和眼睛。指针靠近面板后，视线先响应，头部和发梢稍后跟上，前臂保持固定。移远后逐渐回正。单击头部摸头，空闲约 90 秒打哈欠。`Companion.cs` 使用 30 帧/秒的 Rive 透明片段播放特殊动作。低电量、恢复与无读数会切换动作。面板隐藏时停止动画计时器。背景、字体、阴影和窗口位图在动画帧之间复用。原来的四张静态图仍用于静态预览。

运行 `dotnet run -c Release -f net10.0 -- --preview-widget obj/Ledge` 可以在 Mac 或 Windows 渲染三倍尺寸透明图。预览使用示例数据和程序的绘制代码，不会查询设备或开启自启。查看[有线键盘](design/ledge/Wired.png)、[悬停全名](design/ledge/WiredHover.png)、[无耳机](design/ledge/Example.png)、[耳机已连接](design/ledge/Connected.png)和[低电量](design/ledge/NoAudioLow.png)。

英文版预览命令为 `dotnet run -c Release -f net10.0 -- --preview-widget obj/English en`。查看[英文两行版](design/ledge/en/Example.png)、[三行版](design/ledge/en/Connected.png)和[低电量版](design/ledge/en/NoAudioLow.png)。

[正常](assets/deno-normal.png) · [低电量](assets/deno-low.png) · [恢复](assets/deno-recovered.png) · [未知](assets/deno-unknown.png)

## 验证

在项目目录运行 `dotnet run --project tools/WidgetChecks -c Release` 检查状态和嵌入的 PNG。Windows 上用普通窗口和无边框全屏游戏覆盖面板，确认启动、托盘恢复、复位、耳机行伸缩和切换显示器后面板仍在后面。回到桌面检查拖动、摸头、右键隐藏、重启后的位置和硬件读数。

## 设备范围

- ATK Zero 的 8K L0 和 L1 USB 接收器（`373B:124F`、`373B:1155`）。已有 Windows 真机截图显示 ATK Zero 的 70% 读数。
- Windows 已公开电量并能识别为鼠标或键盘的蓝牙外设。另支持 USB 键鼠连接状态，以及 Windows 识别为移动平台的电脑上的内置键盘。覆盖 ACPI 下的 i8042prt、HID over I²C 和归属系统容器的 USB 键盘。厂商专用连接、固件信息缺失或键鼠身份冲突时可能无法识别。
- 经典蓝牙耳机需有独立的连接信号。先按 Windows 物理设备容器关联蓝牙服务，再按蓝牙地址匹配已连接的耳机。系统返回有效电量时显示百分比，只有连接信号时显示「未知」。相同名称不能用来合并设备。暂未接入纯 LE Audio 耳机。
- 本版扩展 2.4 GHz 接收器和部分插线模式的电量查询，按硬件编号、接口和回包共同判定。包括罗技 HID++ 2.0、Compx、SONiX、迈从、雷柏及部分耳机。详见[协议、验证范围和公开资料](USB-COMPATIBILITY.md)。
- 在 Windows 上退出电乃，双击 `Check-USB.cmd`，会在同目录生成并打开 `Deno-USB.txt`。输入分类和电量读取分开列出。「无电量协议」只表示该编号没有专用电量读取器，有线设备仍可正常显示。报告中的百分比来自本轮查询。

## 从源码构建

开发机使用 .NET 10 SDK 编译两个目标。Windows 分发包只取 `net48` 的 x64 产物。开发用的 `net10.0` 目标保留跨平台检查和静态预览，用户无需安装它。Windows 版本支持情况可查阅[微软说明](https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-10)。

```sh
dotnet run --project tools/WidgetChecks -c Release
python3 tools/package-win.py
dotnet run --project tools/WidgetChecks -c Release -- --package release/1.2.1
```

更新正常表情原画后，先运行 `dotnet run --project tools/WidgetChecks -c Release -- --cache-idle` 重新生成待机纹理，再运行检查。发布版加载绘制时实际使用的 418 × 418 预乘 BGRA 纹理，省去启动时解码整张原图的步骤。

程序入口在 `Program.cs`。托盘由 `BatteryTray.cs` 直接读取 EXE 内的多尺寸头像 `assets/deno-v2.ico`。硬件读数在 `DeviceReader.cs`，蓝牙服务合并在 `BluetoothReadings.cs`。参考 [BatteryHub 公开设备说明](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor#supported-devices)区分系统蓝牙电量和接收器专用协议，电乃独立实现。未引入其它品牌的私有命令。

状态逻辑位于 WidgetState.cs，窗口交互位于 WidgetWindow.cs，WidgetArtwork.cs 绘制完整透明面板及角色，LoginStartup.cs 管理当前用户的登录自启。

## 动画资源与预览

`assets/companion.bin` 和 `assets/idle.skin` 已随工程提供，构建 Windows 程序无需再运行 Rive。更新角色时参考 [动画工程](Motion/README.md)。运行 `dotnet run --project tools/WidgetChecks -c Release -- --motion` 可在 `obj/widget-motion` 输出 510 帧模拟场景，复用正式版的面板绘制和动画解码。预览跳过打哈欠前的空闲等待。

运行 `dotnet run --project tools/WidgetChecks -c Release -- --gaze` 在 `obj/gaze-preview` 输出 313 帧指针轨迹演示。用模拟指针和电量复用正式版的动画与面板渲染逻辑。
