# 电乃 USB 电量兼容性

本次针对 2.4 GHz 接收器和少量有线充电模式。电乃独立实现读取，运行时不依赖 BatteryHub、厂商管理软件或联网服务。Windows 的蓝牙电量、有线键鼠和笔记本内置键盘的连接状态单独处理。

## 1A2C:8FFF 键鼠接收器

同一组八个 HID 集合见于 [多彩 M400](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/3916)、[Redragon Shiva Pro 98](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/3077) 和 [Griffin Pro](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/2428)。电乃核对同一接收器的完整布局后，只在 MI_00 的 FF02:0002 双向 65 字节集合监听推送，不发送厂商查询。另查设备声明的标准电量字段和同一物理设备的 Windows 属性。

- [AK820 Max Plus](https://github.com/MoFeng2223/BrimDeck/issues/613) 的无线样本为 0E 页、66%，[X98](https://github.com/alexandrewillame/shark-deck/blob/main/docs/protocol/keyboard-shinetek.md) 也会主动推送。仅对匹配的 0E 状态显示键盘电量。
- [雷神 ML7](https://github.com/s0ng1v/Octans/pull/255) 的 FD 页样本为鼠标 81%，作者随后说明单次 BC 查询失败。[AOC GKM100](https://github.com/wushuai0802/myfinder-device-battery/issues/1678) 的同页读数却来自键盘。FD 页只显示为“键鼠接收器”，不据此判定鼠标型号、配对或修复结果。
- 仅接受带零报告编号、AA 55 CC 33 前缀、无线状态 1、标志 0 或 1、数值 1 至 100 的相应状态帧。[USB 模式 3](https://github.com/MoFeng2223/BrimDeck/issues/614)、断开或超过 15 秒未刷新时不再沿用推送值。无有效值时仅表示接收器已插入。

测试用公开报文前缀补零至 65 字节，核对错页、断开、过期、接口不符及多设备共存。回放不能证明所有同编号固件都推送电量。

## 如何理解测试结果

- 电乃的电量协议表包含 355 个 USB 硬件编号。同一产品可能有多个编号，多个品牌也可能共用一个编号。
- 对照[公开设备清单](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor#supported-devices)中上一轮保留的 55 条记录，去重后共 53 个编号。1.1.2 有 23 个进入接口检查，1.1.3 有 50 个。表中「旧版入口」沿用最初的对照基线。ATK Zero 的两个接收器和插线编号作为独立对照，未计入 53 个。插线编号 373B:1154 使用单独的目标地址。
- [逐项对照表](release/Compatibility/Deno-MultiDevice-check.csv)比较编号筛选。实际读取还要通过接口匹配、打开设备、查询、收包和校验。硬件清单来自特定项目的反馈，不能代表市场占有率或实机成功率。
- 在 Mac 上构建 Windows x64 .NET Framework 4.8 包，并用同一份 C# 查询逻辑运行离线回放。测试包含公开抓包、按协议构造的模拟帧、无响应和错误报文。共用一条协议的各型号可能复用同一测试帧。未在本轮连接 Windows 真机验证。

## 1.2.16 无线键盘

- 迈从 K99 V3 也使用下述九集合。仅在产品名为 `MCHOSE K99 V3 2.4G` 且各集合没有冲突时，选择 MI_02 FF31:0074 的无编号 65 字节双向报告。参照[硬件复核与唤醒问题](https://github.com/ferloom/Wireless-Device-Battery-Monitor/pull/1378)，只读 05 页偏移零，核对命令、偏移、长度、校验和、有效负载和百分比。避开通用接口和静态 03 页。托盘每十分钟最多查询一次，空闲 30 秒暂停，不保存配置。第三方有 36% 实测，电乃只回放了合成响应。
- 迈从 A7 Pro 仅在 `5253:1021` [五个集合](https://github.com/wushuai0802/myfinder-device-battery/issues/3723)及产品名 `MCHOSE A7 Pro` 均匹配时启用。MI_02 FF01:0001 最大 65 字节，Feature 11 必须为 21 字节。不向另外的 61 字节集合写入。参照[协议说明](https://github.com/zzxzzk115/mchose-control-linux/blob/2017ba8b96ee2dea124a018f71f9fc7166cc5466/PROTOCOL.md)与[公开身份帧](https://github.com/Orrick-oss/BatteryMonitor/blob/e0b8bf372d747c77748785ab03bf44941d66a133/src/protocol.rs)，核对身份、无线模式、连接位与读数范围。76% 来自第三方样本。电乃离线回放覆盖同系名称冲突、回显、断开与越界，未验证其他固件。
- 迈从 G87 V2 与其他键盘共用 `3837:3033`。按[九个 HID 集合](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/5237)识别键盘接收器。只有 MI_01 的产品名为 `MCHOSE G87 V2 2.4G`、其他产品名无冲突、0001:0000 双向均为无编号 65 字节报告时才查询。按[公开协议](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/providers/mchose_glw_keyboard.py)只读活动配置索引及两段配置，核对命令、长度、偏移和电量范围。不更改配置，不记录配置内容。[其他项目的实机读数](https://github.com/wushuai0802/myfinder-device-battery/issues/3944)与电乃的离线模拟回放分开评价。
- [GS3101T-PRO](https://github.com/wushuai0802/myfinder-device-battery/issues/4028) 与[狼途 T87](https://github.com/wushuai0802/myfinder-device-battery/issues/4000) 同用 `0C45:FEFE`，要求九集合及两个控制接口产品名一致。仅对匹配的 GS3101T-PRO 按[高斯驱动](https://ganss.driveall.cn/assets/layout-classic-ExAYBiru.js)的 GET_DEVICE_INFO 读取 FF60 双页，在两页回显正确、设备标识为 0C45:8009、模式为 2 且电量为 1–100 时采信。设备标识和模式为保守筛选条件，尚无该型号实机原始应答验证。T87 从 1.2.19 起使用上文的独立匹配条件。
- [K600S 采样](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/5066#issuecomment-8018537553)中 557 次读取的报告 06 不变，不能据此推断电量。[狼途 L98](https://github.com/wushuai0802/myfinder-device-battery/issues/4100) 与狼蛛 S98 也有相同的六集合，不能据此区分型号或套用电量命令。

## 蓝牙键盘与共享接收器

- [BatteryTray 的 K618 测试](https://github.com/gabrielhxcx/BatteryTray#teclado-k618-só-no-modo-bt1)和 [BatteryBar 的接收器处理](https://github.com/serpa18/BatteryBar/blob/main/Sources/HID/KnownReceiverDriver.swift)提供了一种替代方案。部分使用 25A7:FA70 的键盘在低功耗蓝牙下提供电量，配对名称为 BT5.0 KB。[RKG68 实测](https://github.com/borosf/rkg68-battery#why-usb-c-only)是反例。此名称也可能出现在[其他接收器对应的键盘](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/akko_keyboard_receiver.md)上。不能仅据名称确认型号，不能把蓝牙值赋给 USB 接收器。
- 参照 [Voltray](https://github.com/Octaz08/Voltray/blob/89f27642414e3e099550e0b00dc848a13b5cb1e8/app/src/bluetooth.rs) 和 [Volt](https://github.com/Comasss/volt/blob/ecb5db1391ae5f68cd7f056d5ad356c601079619/src-tauri/src/providers/bluetooth.rs) 的 Windows 电量属性与设备归属处理。电乃只在标准 180F 服务缺少独立容器时，按物理父设备和完整蓝牙地址交叉核对。仅在类别缺失或键鼠功能并存时用完整名称 BT5.0 KB 辅助分类。此名称不触发任何设备查询。用模拟节点覆盖同名双设备、反向枚举、真实零值、错误服务与地址错配，尚无电乃实机验证。

## 接收器补充验证（2026-12-29）

- [爱国者 N18max 数字键盘](https://github.com/wushuai0802/myfinder-device-battery/issues/3582)和 [2.4G Mouse](https://github.com/wushuai0802/myfinder-device-battery/issues/3915)使用相同的 `1EA7:0066`、0200 版本和六个 HID 集合，两份记录都出现过鼠标 56%。按明确的键盘名称阻止鼠标查询，型号只在精确匹配时显示。启动键盘接口本身不能证明有独立键盘。鼠标先查已声明的标准电量。其他编号的固定值报告不能证明该鼠标返回的百分比准确或错误。
- 对[雷柏 VT3 V2](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/890)保持匹配集合的只读句柄，减少每 30 秒只监听 5.5 秒造成的漏收。等待期间仅补查同一接收器的 Windows 电量。拔除设备即停止监听，单次检查仍有 5.5 秒上限。四条公开帧都是 100%，不同电量、间隔、错页和断连为离线对照。监听失败只保留错误类别。
- 漫步者 G2 系列 `35BB:A009` 的 MI_03 仅在同一集合明确声明两种标准电量字段且 Feature 读取无值时，才补查唯一的输入快照。模拟描述符和系统属性验证了选择、冲突和零值处理，尚未证明具体固件提供这些数值。
- 按 [USB-IF HID Power Devices §4.2.3–4.2.5](https://www.usb.org/sites/default/files/pdcv11.pdf#page=36)，`85:66` 剩余容量需要同报告、同集合的 `85:2C` 模式为 2 才按百分比使用。拒绝未知单位和越界，保留相对电量与标准强度的独立处理。
- 笔记本仍检测到明确的外接键盘接收器时，保留标为上次读数的历史电量。拔出后回到内置键盘。另一台设备的本次有效值优先于旧值。历史值不计作当前电量。

## 1.2.19 接收器与蓝牙验证记录

- [狼途 T87 接口](https://github.com/wushuai0802/myfinder-device-battery/issues/4000) 与[原厂驱动](https://langtu.driveall.cn/assets/layout-classic-QUpyWhzQ.js)对照，仅接受 0C45:FEFE 九集合、两个控制接口名称均为 Langtu T87-2.4G、其他名称无冲突、MI_03 FF60 双向无编号 33 字节。按原厂 GET_DEVICE_INFO 读取两个 24 字节数据页。第一页面的 0C45:8006 和模式 2 为保守过滤条件，第二页地址及结束标记也要一致。已模拟错配、缺页、错页和无效电量，缺少该型号的实机回复。0C45:8006 也用于其他键盘。
- [V83P 原始蓝牙读数及品牌更正](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/3993#issuecomment-7054263997)仅用于蓝牙识别，不推断 USB 型号。系统读数冲突或同一容器混入不同蓝牙地址时不合并。电量服务只在已连接、地址相同且名称符合条件时读取。狼蛛 S98、S100 的蓝牙电量不会代替接收器电量。
- [G2 无线 7.1](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/1259)与 [G2 S](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/3991) 共用 35BB:A009 三集合。按 MI_03 消费控制 3/0/0、2/2/16 及 FF02 双向 64 字节核对，标准电量无值才检查同一设备及容器的 Windows 电量。未发现可验证的厂商电量回复，不使用 A209 的命令。配对名 HECATE G2 Wireless 7.1 与 AULA-G7 仅在低功耗蓝牙连接下补查标准电池服务。
- [Windows 手柄电池报告](https://learn.microsoft.com/en-us/windows/uwp/gaming/input-practices-for-games#get-the-state-of-the-battery)只补充单个无电量、硬件编号一致且读取前后槽位及对象稳定的手柄。粗略报告按极低、低、中等、充足显示，详细容量换算值标为近似。不会把有线状态当作满电。以上系统属性、蓝牙和手柄分支已离线回放，未在电乃实机上验证。

## 1.2.18 接收器验证记录

- 雷柏 VT3 V2（`24AE:1462`）只监听 MI_01 的 FF00:0002。按[公开实测记录及后续回复](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/890)回放了四条 19 字节的报告 07，配对产品编号均为 4662，电量均为 100%。不使用其他厂商通道，不推断充电状态。错配、短帧、空值和越界测试为模拟输入。
- 狼蛛 G7 普通版按[公开布局](https://github.com/wushuai0802/myfinder-device-battery/issues/3926)核对 `0E6A:0110`、AULA-G7 名称、MI_03 FF02:0002 双向 65 字节与 MI_04 000C:0001 双向 16 字节。仅使用标准 HID 电量字段或同一设备的 Windows 电量属性。无读数时只显示接收器，不推断耳机开机。未验证普通版的厂商电量协议，不套用 Pro 和 V2。
- [狼蛛 S100 驱动](https://www.aulacn.com/index/index/search.html?keyword=S100) 1.0.4.9 的配置列出有线 7384、7885 和无线 7FFF。静态检查发现电池图标资源和无线灯效、握手及休眠设置，未确认可读取电量的无线报文。[同编号六集合](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/2878)不能区分 S100、S98 及其他键盘。仅在产品名明确时标注型号。[蓝牙模式](https://manuals.plus/aula/s100-wireless-mechanical-keyboard-manual)支持识别 AULA-S100_1 至 AULA-S100_3，蓝牙读数只归属相应蓝牙设备。S100 和 G7 的系统读数均为离线模拟，尚无电乃实机验证。

## 接收器的备用电量来源

- [新盟 M75 的公开实机记录](https://github.com/youmikk/X-Battery/commit/9595038491ac7e8f4cb16e26ebf97b2b2359edf1)给出了完整的 99% 状态帧。仅对 0C45:FEFE、版本 0138、产品名 2.4G Dongle、单独 MI_03 的 FF60:0061 双向 33 字节无编号报告使用此路径。先校验电量，再查配对键盘身份 0C45:8006。身份不符不显示读数。该配对编号也由其他键盘使用，1.2.19 起即使校验成功也不推断品牌。身份回复用公开前缀和合成尾部回放。普通 SONiX 和共用状态页在原有超时内继续等待有效帧，避免把空页当作读取结束。
- Windows 未给出有效 BatteryLife 时，补查同一设备的 [BatteryPlusCharging](https://learn.microsoft.com/windows/win32/properties/props-system-devices-batterypluscharging)。只对该组合属性按 0–100、101–200 和 201 以上分区，忽略未知状态。狼蛛同布局的 FF01:FF01 四字节集合和 FA70 的 FF01:0000 八字节集合只补读 Windows 设备属性，绝不把短报告本身当百分比。组合属性已做全字节范围模拟，无法据此确认特定固件会提供该属性。
- [S98 的同编号实测](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/aula_1a2c_7fff.md)中旋钮有输入时两个厂商集合都无推送。[RK61 电池码](https://github.com/xndrv/rk61/blob/main/BATTERY-TEST.md)来自键盘内部无线模块，未验证通过 FA70 的 USB 报告传回电脑，不换算百分比。HS6209 的链路帧和 SONiX 的回显、空值、校验失败及越界只记录固定诊断分类，不保留原始内容。

- 针对下列四类接收器，补查 Windows 为[复合设备每个 USB 功能创建的独立节点](https://learn.microsoft.com/windows-hardware/drivers/hid/plug-and-play-support)。它位于 HID 集合和物理接收器之间。只有接口号、硬件编号、父节点和设备容器都匹配时才读 BatteryLife。若只有这一层提供有效值，诊断标记为 `WindowsUsbFunction`。与 HID 读数冲突时不显示百分比。
- 若 `25A7:FA70` 九集合键盘的 FF02 和 FF01 分别声明了标准电量字段，且前者读取失败，则补读同一接收器的唯一标准输入电量快照。成功读到 0%、忙碌或限频时不执行补读。测试使用模拟的系统属性和标准字段，不能据此断定实际固件声明了电量，也不把专用报告 06 的固定字节当成电量。
- [高斯 GS3101T-PRO 的后续说明](https://github.com/wushuai0802/myfinder-device-battery/issues/4028)包含 AI 分析，缺少可核对的电量原始回复。原厂驱动的灯效同步路径会读取附加字段，但该型号配置没有启用灯效同步，因此不发送该路径的命令。

- 当 USB 父设备和设备容器没有有效电量时，对以下四类已匹配的接收器检查同一物理设备的 [HID 接口属性](https://learn.microsoft.com/windows/win32/api/cfgmgr32/nf-cfgmgr32-cm_get_device_interface_propertyw)和子设备节点上的 [BatteryLife](https://learn.microsoft.com/windows/win32/properties/props-system-devices-batterylife)。只读 Windows 已提供的属性，不打开输入流，不发新命令。仅接受设备类别匹配、容器唯一、读取前后身份一致、各有效来源不冲突的 0–100 单字节值。反馈中用 `WindowsHid` 区别于父设备和容器的 `WindowsBattery`。此路径用合成属性和接口组合验证，具体固件是否上报仍需实测。
- [狼蛛同编号接收器的实测记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/research/receiver-followup-2026-12-14.md)未验证 AA 55 查询，不向 S98 发送该指令。[同名通用接收器的实测及后续更正](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/3993)也表明不能把 0C45:FEFE 和通用名称当作具体型号。绿联 2B89:0043 的集合或父设备有明确键盘身份时，跳过鼠标识别和专用查询。

- [YUNZII B98 PRO](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/5231) 和 [ERA75](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/1111) 的九个集合、长度和编号一致。仅在两处产品名相符、九个集合齐全时标注型号。沿用现有协议，不从型号推断电量。[ATAS ZA641](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/5085) 与狼蛛 S98 的六个集合也相同，不能只凭布局标作 S98。
- [RK98 实测更正](https://github.com/wushuai0802/myfinder-device-battery/issues/3982#issuecomment-7999646239)指出，报告 06 只有七字节负载，第九字节超出报告范围。充电前后不变的状态不能换算为电量。[绿联 0043 实测](https://github.com/School-User/ugreen-mouse-hyprland#protocol-notes)的 B5 67 也不是可验证的电量值，不套用另一接收器的 B5 33 命令。

- 绿联和 VGN 鼠标有可用的标准电量字段时先读该字段，包括有效的 0%。若读取未取得值，这两类鼠标中只有已确认的 VGN 接收器会尝试专用查询。若设备正在读取或处于限频期，则不追加查询。离线测试从接口分组运行到面板选行，模拟标准字段失效、同编号双接收器、独立键鼠和多接口共存，不能代替具体固件的实物验证。

- 对已匹配的 `0C45:FEFE`、`1A2C:7FFF`、`25A7:FA70` 键盘和 `2B89:0043` 鼠标，已有读数优先。没有电量时，检查当前 USB 父设备和对应的 [Windows 设备容器](https://learn.microsoft.com/windows/apps/develop/devices-sensors/device-information-properties)是否提供 [System.Devices.BatteryLife](https://learn.microsoft.com/windows/win32/properties/props-system-devices-batterylife)。只接受同一在线设备提供的 0–100 单字节百分比，拒绝共享容器、已知蓝牙容器、读取中换设备和未知状态。设备路径及容器标识仅留在本机。
- 标准 HID 增加 [RelativeStateOfCharge](https://www.usb.org/sites/default/files/pdcv11.pdf#page=37)（电池页 85，用法 64），仅接受逻辑范围 0–100 的单值。`0C45:FEFE` 厂商查询无读数时，也会检查同一物理设备上声明的标准电量字段。系统属性与 HID 备用路径以合成输入回归，不能据此声称具体固件提供这些字段。
- [F87ProV2 的实测查询记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/providers/aula_keyboard.py)指出休眠后首次请求可能无响应。仅当产品名和接口匹配、请求写入成功且未收到回复时再查一次。错页、回显及 MINI 60 HE PRO 不重试。[SMART875](https://github.com/wushuai0802/myfinder-device-battery/issues/3690) 和 [MINI 68 HE PRO](https://github.com/wushuai0802/myfinder-device-battery/issues/3609) 具有相同的九集合布局，需两个控制接口产品名一致才标注型号，不能套用 F87 查询。
- [CompX 九集合记录](https://github.com/wushuai0802/myfinder-device-battery/issues/3718)显示 `25A7:FA70` 的输入报告 02 和 Feature 报告 06 均为 8 字节，与 [17 字节协议](https://github.com/battery-hub/battery-hub/blob/main/src/main/hid/drivers/kysona.js) 的报告 09 和 08 均不匹配。[同编号实测](https://github.com/battery-hub/battery-hub/issues/433)也未获得有效读数。未发现可据此实现的厂商电量读取方式。

## 1.2.12 新增范围与限制

以下结果来自公开设备记录、协议报文和本地离线回放。电乃尚未在这些实物上逐台验证。

- [英菲克 IN9 星闪接收器](https://github.com/wushuai0802/myfinder-device-battery/issues/959)（`7768:642C`）在 MI_01 的 FFB2:0001 上持续只读监听 64 字节报告。约每 30 秒一次的心跳以 `06 FA 03 00 00 03` 开头，下一字节是百分比。型号以[报告者的更正](https://github.com/wushuai0802/myfinder-device-battery/issues/736#issuecomment-6968213711)为准。[实机复核](https://github.com/wushuai0802/myfinder-device-battery/issues/959#issuecomment-7596967690)支持过滤连接切换时的瞬态零值，尚不能用第八字节判断充电状态。
- [北通鲲鹏 70C 的接口和读数记录](https://github.com/wushuai0802/myfinder-device-battery/issues/3125)（`20BC:5174`）来自 [v1.4.4-beta.2](https://github.com/wushuai0802/myfinder-device-battery/blob/v1.4.4-beta.2/engine/providers/betop.py)，该版本对这一编号仅用明文 `02 15`，记录中的 100% 尚未经独立电量计核对。电乃仅在接收器产品名、复合接口、双向报告 02 和唯一匹配的 XInput 槽位都确定后查询。按[同系列 70A 抓包](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/212#issuecomment-7157982693)校验回复，第三字节为百分比。无法绑定时保留系统状态，绝不把有线标记换算为满电。
- [iLovbee B98](https://github.com/s0ng1v/Octans/pull/263) 和其他键盘共用 `3554:FA09`。仅对 SIN、2.4、版本 3001 和 MI_01 的 FF02:0002 双向 20 字节接口启用被动监听。验证帧头、状态和校验和，排除休眠帧及插线时跳出的异常 50%。
- [绿联接收器](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/4505)（`2B89:0043`）按六集合识别鼠标。该编号的 B5 状态符合通用 [HS6209 格式](https://github.com/battery-hub/battery-hub/blob/main/src/main/hid/drivers/hs6209.js)也无法保证百分比准确。自 1.2.17 起不对它发起此查询，隔离旧版来源不明的鼠标缓存，仅采用标准 HID 或 Windows 的有效读数。没有读数时仅显示接收器。离线测试覆盖同机键鼠及有线手柄、系统零值和正常中间值，未在该接收器上实测系统电量。
- `25A7:FA70` 的[九集合布局](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/4768)可识别键盘接收器，不能区分多个品牌。FF02 仅有 8 字节 Feature，未发现可证实的厂商电量应答，不发送 17 字节查询。

## 接收器识别与查询范围

- `32C2:0027` 是多款鼠标共用的编号。仅在接口 2 的 FF0F:0001、32 字节输入和 16 字节输出匹配时查询鼠标状态。回放[英菲克公开报文](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/1141)，按[同系列在线标志](https://github.com/ferloom/Wireless-Device-Battery-Monitor/pull/1230)过滤离线和短暂的零值。未确认具体联名款固件。
- `088D:052F` 先核对接收器名称、接口和 Feature 报告 0F 的长度。已有回复带 M536 和 LX 标识，或冷启动全零缓存且同一物理接收器的六个集合全部匹配时，使用[原厂查询记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/docs/lingbao-m1pro.md)中的设备信息请求，每分钟最多受理一次。打开失败或系统拒绝请求时不进入一分钟冷却。首读和查询后遇到忙、回显、延迟或暂时读不到时，按[驱动的忙状态时序](https://github.com/lj991213/LB-M1Pro-Config-Mac/blob/main/PROTOCOL.md)每隔 100 毫秒只重读一次，最多三次。回复必须带 M536 和 LX 标识。充电占位值不显示，重复或缺少活动标志的有效样本只作上次读数。公开样本为 65%，活动状态的变化使用模拟数据。
  - [凌豹原厂驱动中心](https://www.lingbaoes.com/hub)的 LingBao-M1 Mouse Setup 20240117 和 LB-M1Pro Setup 20240903 均为 1.0.2，配置同为无线 `088D:052F`、Identify `M536`、传感器 `3325`。两版 CDevSprime 的设备信息查询都是 0x30，Feature 报告 0F 共 33 字节。数据从偏移 7 开始，电量、充电和无线状态分别位于报告的 18、19 和 21。LB-M1 Setup 20251023 改为无线 `089D:062F`、Protocol 3，不套用该查询。不会仅凭产品系列或共用编号断定具体型号。
- `0C45:FEFE` 共用接收器根据 MI_03 产品名和 33 字节双向 FF60:0061 接口区分[狼蛛](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/providers/aula_keyboard.py)、[前行者](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/providers/eweadn_x87.py)和[黑爵](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/providers/ajazz_ak980.py)的查询方式。未匹配的保留既有 SONiX 查询。仅在完整产品名和接口均匹配时使用以下两种查询，MI_04 不发命令。
  - [AJAZZ AK820MAX 公开实机记录](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/2854)中，MI_03 的 33 字节接口伴有同一接收器的 MI_04 FF59:0061 65 字节接口。旧查询无电量时，读取地址 0 和 24 的两页设备信息，核实 0C45:8044、无线模式及第二页回显。公开双页离线回放为 99%。
  - [AJAZZ AK980 PRO 2.4G 的 65 字节固件](https://github.com/wushuai0802/myfinder-device-battery/issues/966)在 MI_03 请求 48 字节数据，核实 0C45:8039 和无线模式。测试用公开应答前缀补零。33 字节固件保持原查询顺序。
- `05AC:024F` 的 520 和 6 字节 FF00 键盘组合仅识别连接。`1A2C:7FFF` 的[无线键盘布局](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/aula_1a2c_7fff.md)仅显示接收器，蓝牙模式优先使用 Windows 提供的电量，已连接且名称明确为 S98 或 S100 的低功耗蓝牙键盘缺少电量时尝试标准 180F/2A19 服务。仍无可靠的 [2.4 GHz 电量应答](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/research/receiver-followup-2026-12-14.md)。[狼蛛 S98 原厂说明书](https://www.aulastar.com/uploads/soft/20260612/1-26061216325S02.pdf)第 3、8 页列出蓝牙配对名 AULA-S98 3.0 和 AULA-S98 5.2，以及 Fn+B 查看 F1 至 F10 电量灯的方法。电乃不会把灯格或其他设备的读数当作接收器电量。[原厂 S98 驱动](https://www.aulastar.com/keyboard/list_29_5/) 1.0.3.2 的配置区分有线 1A2C:7680 和无线 1A2C:7FFF。静态核对发现无线 BB AA 99 88 帧用于灯效与握手，未找到可解码的电量查询，和[同型号实机记录](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/aula_1a2c_7fff.md)一致。
- `391D:1A37` 使用 [VGN 网页驱动](https://drive.vgnlab.com.cn/)的 Dragonfly F1 V2 Pro+ 设备定义。按[型号表](https://drive.vgnlab.com.cn/assets/index-CJRhA9t1.js)匹配接收器、设备名和 FF04:0001，核对双向报告 08。[传输层](https://drive.vgnlab.com.cn/assets/vendor-misc-DrrAWDCa.js)根据对应接口确定长度，电乃仅接受含报告号 21 或 64 字节的布局，不访问 FF60。按[鼠标协议](https://drive.vgnlab.com.cn/assets/vendor-bytech-BFFWoupK.js)先用 FD 握手，校验通过后才请求 02 状态。核对长度、连接标志和校验和，屏蔽充电位。握手中的设备标识不记录。按原厂格式离线回放，未在电乃上连接实机验证。

## 1.2.8 电量读取修正

- 小米机械键盘 MK71 Pro（`2717:50A8`、`2717:50A9`）按[小米官方驱动](https://www.mi.com/service/smart/59479/drivers) G-HUB 1.1.0.31 的键盘接口和状态查询格式实现。常规 HID 电量字段仍优先。厂商查询只使用唯一的 `FF1C:0092` 64 字节双向接口，发送 `04 20 00 1A 06` 后补零，读取偏移 8 的百分比。已移除 1.2.6 按 X1 鼠标推测的 Feature 请求。回归测试按原厂格式模拟回复，并保留 T1 同系列鼠标的独立电量。
- HECATE G2 无线版 `35BB:A209` 的 HID 接口不可用时，可以从当前存在的 [MI_00 音频接口](https://github.com/leeytsang/Hecate-G2-Control/blob/18eeb2cf0c2b7674cbe756ab4618fe8461635b82/README.md)识别接收器。电量仍走独立蓝牙服务。按[公开协议](https://github.com/leeytsang/Hecate-G2-Control/blob/18eeb2cf0c2b7674cbe756ab4618fe8461635b82/src/PeripheralBattery.Core/Protocols/EdifierBleProtocol.cs)核对每帧的命令、长度、校验和与百分比，已回放[带前缀的 61% 通知](https://github.com/leeytsang/Hecate-G2-Control/blob/18eeb2cf0c2b7674cbe756ab4618fe8461635b82/tests/PeripheralBattery.Core.Tests/EdifierBleProtocolTests.cs)。7.1 版 `35BB:A009` 只使用 Windows 提供的蓝牙电量，未确认其接收器支持独立电量查询。以上未连接反馈人的设备实测。

## 1.2.7 新增范围与限制

- 部分狼蛛 V3 Pro 等鼠标使用 `3554:FB35` 接收器或 `3554:FB36` 插线连接。按同一物理设备的 FF02、FF03、FF04 和 FF05 接口校验后使用 17 字节 CompX 协议。共享编号不代表品牌，只有设备明确上报时才显示具体型号。验证采用[接口记录](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/274)、[同系列查询格式](https://github.com/ferloom/Wireless-Device-Battery-Monitor/pull/1328)和回放数据，未逐台实测。

## 1.2.6 新增范围与限制

- 漫步者 HECATE G2 无线版（`35BB:A209`）使用独立的低功耗蓝牙通道。请开启电脑蓝牙和耳机，并保留 2.4G 接收器。Windows 版仅在识别到一个匹配接收器时尝试发现设备，要求同一地址具有 EDIFIER BLE 名称及 F700 服务，存在多个候选时停止。仅订阅通知并查询电量，不改音效、不配对、不保存或上传地址。未开启蓝牙、系统拒绝访问或收不到广播时仅显示接收器。7.1 版（`35BB:A009`）不套用这条命令。已回放[公开的 61% 回复](https://github.com/leeytsang/Hecate-G2-Control/blob/18eeb2cf0c2b7674cbe756ab4618fe8461635b82/tests/PeripheralBattery.Core.Tests/EdifierBleProtocolTests.cs)，本轮未在 Windows 实机验证[蓝牙连接](https://github.com/leeytsang/Hecate-G2-Control/blob/18eeb2cf0c2b7674cbe756ab4618fe8461635b82/src/PeripheralBattery.Windows/Bluetooth/EdifierG2Client.cs)。
- 小米 MK71 Pro（[硬件编号](https://letmedrive.cn/en/k/mk71-pro) `2717:50A8`、`2717:50A9`）优先读取标准电量字段。仅当同一设备有唯一的 MI_02 厂商接口及 65 字节 Feature 报告时，尝试 [Xiaomi G-HUB 同系列电量查询](https://github.com/fengliu19667/battery-viewer-rs/blob/main/src/xiaomi.rs)。命令依据同驱动的 X1 记录，键盘测试回复为模拟数据。未确认键盘固件是否响应，校验失败保留 USB 状态。泰坦精英 T1 Pro 的接收器路径见 1.2.4。
- 狼蛛 F99 与 F99 Pro 的有线通道（`258A:010C`）先核实 [型号代码](https://github.com/BakulBd/OpenKey/blob/main/docs/MODEL_GUIDE.md)，再经唯一的 [520 字节 Feature 接口](https://github.com/xx12ek/aula-f99-pro-hub/blob/d66ece86fababbe2c8f5002503273a63b4892445/docs/PROTOCOL.md) 查询。实测协议来自 Pro，电乃用模拟回复回放两个型号。无线通道（`3554:FA09`）明确报出 F99 名称时允许单独匹配 FF02 集合。另按公开的 [1915 键盘接口](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/1821) 和 [B6A4 鼠标接口](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/1232) 分别识别接收器，不据此推断它们是 F99，也不在这些编号上发送 F99 查询。
- 宏碁 OKR232 同系列的 `32C2:0018` 允许从同一 USB 父设备的其他接口核对接收器名称。区分[套装接收器](https://github.com/wushuai0802/myfinder-device-battery/issues/2696)和[鼠标单品](https://github.com/wushuai0802/myfinder-device-battery/issues/3268)。仅显示确认过的键盘接收器状态，鼠标百分比不用于键盘。
- 标准 HID 补充了消费控制和电源集合。优先选择唯一有效的 Feature 字段。没有可用 Feature 时，可在明确声明标准电量字段的非键鼠输入集合中用 [HidD_GetInputReport](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getinputreport) 读取一次状态。不会打开键盘按键或鼠标移动的数据流。

## 1.2.5 新增范围与限制

- 狼蛛 SC580 系列共用的 `248D:5B5F` 和 `1D57:FA65` 鼠标接收器在电量接口不可用时保留接收器状态。`A8A5:2255` 的不同接口名称冲突时不指定型号。协议匹配后只替换同一个物理接收器的占位行。
- `320F:5088` 的部分键盘缺少 FFEF 集合。对于无法确认查询协议的变体，核对同一设备的键盘、宏键、鼠标、33 字节辅助接口和 FF1C 集合后仅显示接收器。[共享编号与协议](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/atk_keyboard.cpp)
- 迈从 `291D:385D` 接收器在没有有效电量时单独显示接收器状态。S9 PRO、G9、V9 的早期硬件不发送电量查询。未取得确切产品名时不标注具体型号。[协议与硬件差异](https://github.com/wushuai0802/myfinder-device-battery/blob/f6034ce379e8d934a1934c5ed575f803a5201f3d/engine/providers/mchose_headset.py)
- 以上显示逻辑使用设备接口组合和模拟回复回放测试。接收器状态不参与在线设备计数。诊断仅补充与硬件编号匹配的预设型号，不包含原始设备名称。

## 1.2.4 新增范围与限制

- EPOS H3PRO Hybrid 有线（`1395:0101`）和无线（`1395:0303`）均检查 107 字节接口、目标地址和 CRC。无线先确认耳机在线，再查询电量。仅插接收器时不显示耳机。回放采用公开有线 40% 报文与按协议构造的无线回复。[有线报文](https://github.com/Sapd/HeadsetControl/pull/631/files) · [接收器协议](https://github.com/wushuai0802/myfinder-device-battery/blob/f6034ce379e8d934a1934c5ed575f803a5201f3d/engine/families/builtin/epos_h3pro_dongle.json)
- 英菲克 IN9 升级版、泰坦精英 T1 Pro 等共用的 `249A:5C2F` 在匹配的 33 字节接口监听通知，必要时查询状态并校验在线位和校验和。95% 回放验证同系列协议，不能据此区分品牌。[IN9 接口](https://github.com/wushuai0802/myfinder-device-battery/issues/3434) · [状态报文](https://github.com/battery-hub/battery-hub/blob/b919f2fdca5d375067574776710ec71cf573e502/test/ajazz-aj179-v2.test.js)
- 前行者 E7 PRO（`A8A5:2255`）按产品名与接口区分 64 和 65 字节协议。部分固件始终返回 100%，64 字节 E7 暂不显示这个值，真实满电时也可能缺少读数。73% 为模拟回复。[设备记录](https://github.com/wushuai0802/myfinder-device-battery/issues/1997) · [协议](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/64b34d0edbbde8bab4440e606ced49ee2c56f811/src/drivers/ajazz_aj139.rs) · [固定满电问题](https://github.com/wushuai0802/myfinder-device-battery/blob/f6034ce379e8d934a1934c5ed575f803a5201f3d/engine/providers/mchose.py#L1803-L1813)
- `248D:5B5F` 核对型号与序号后读取鼠标电量，`1D57:FA65` 只监听已知格式的报告。V9 系列 `3837:600A` 仅查询 FF90 接口。[SC580SE](https://github.com/wushuai0802/myfinder-device-battery/blob/f6034ce379e8d934a1934c5ed575f803a5201f3d/engine/providers/aula_sc580se.py) · [FA6x](https://github.com/wushuai0802/myfinder-device-battery/blob/f6034ce379e8d934a1934c5ed575f803a5201f3d/engine/providers/fa6x_passive.py) · [V9](https://github.com/wushuai0802/myfinder-device-battery/blob/f6034ce379e8d934a1934c5ed575f803a5201f3d/engine/providers/mchose_headset.py)
- 狼蛛 F99 同系列 `3554:FA09` 首次查询超时后尝试另一种请求。共享编号不足以确认 F99 的其他变体。小米 MK71 Pro 插线后尝试读取标准 HID 电量字段。宏碁 OKR232 同系列接收器匹配键盘接口时单独显示键盘状态，不套用鼠标电量。[F99 协议](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/64b34d0edbbde8bab4440e606ced49ee2c56f811/src/drivers/aula.rs) · [接收器记录](https://github.com/wushuai0802/myfinder-device-battery/issues/2696)
- 漫步者 HECATE G2 的 `35BB:A209`、`35BB:A009` 接口不向音效端点发电量命令。A009 从 1.2.19 起也检查 Windows 的设备属性。蓝牙连接的 G2、F99、MK71 Pro 和 OKR232 在 Windows 提供对应电量时按设备地址匹配。[G2 记录](https://github.com/wushuai0802/myfinder-device-battery/blob/f6034ce379e8d934a1934c5ed575f803a5201f3d/engine/research/receiver-followup-2026-12-14.md)

## 1.2.3 新增范围与限制

- 英菲克 F1 二代所在的 HS6209 系列接收器（含 `1EA7:0066`、`32C2:0018`）仅从 FFB5:0001 的 B5 01 状态回复取鼠标电量。旧版曾把 B5 05 的连接标志当作电量，旧缓存不再沿用。普通请求无响应时改用 HID 输出报告。键鼠套装的键盘电量仍待确认。[协议说明](https://github.com/battery-hub/battery-hub/blob/b919f2fdca5d375067574776710ec71cf573e502/src/main/hid/drivers/hs6209.js) · [英菲克同系列实测](https://github.com/minghao680/mouse-battery-tray/blob/master/MouseBatteryTray.cs#L717-L739)
- ATK V75K 对应的 `320F:5088` 接收器新增 64 字节 FF1C:0092 接口匹配。没有产品名时须另有同一键盘的两组特征接口，不推断具体型号。V75K 使用模拟回复，通用键盘回放公开的 86% 报文。[ATK 协议参考](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/atk_keyboard.cpp) · [通用键盘实测](https://github.com/battery-hub/battery-hub/issues/407)
- 雷柏 VT3S V2 无线接收器（`24AE:1464`）仅监听 FF00:0002 的 19 字节报告。若暂无读数，可移动鼠标后刷新。接口与读数来自[公开设备记录](https://github.com/wushuai0802/myfinder-device-battery/issues/2173)，测试帧按协议构造。
- 英菲克 IN9 升级版、泰坦精英 T1 Pro 等共用 `249A:5C2F`，只标记鼠标接收器已连接，不推断型号、在线状态或电量。未匹配协议的复合键鼠在反馈预览中补充接口编号和报告长度，不包含设备名称或原始数据。

## 1.2.2 新增范围与限制

- 迈从 G87 插线（`41E4:2201`）按外接键盘显示。通过 MI_01 的 FF00:0001、520 字节 Feature 06 核对型号并读取电量，查询失败时仍显示 USB 连接。回放使用公开接口和按协议构造的数据。[Windows 接口](https://github.com/wushuai0802/myfinder-device-battery/issues/3088) · [型号签名](https://github.com/Dino-VN/GearApp/blob/77aeb9e1bfbc8eb7c3cb687bca35103f72b9c2ee/src/providers/mchose/catalog.rs#L407-L413) · [读取协议](https://github.com/Dino-VN/GearApp/blob/77aeb9e1bfbc8eb7c3cb687bca35103f72b9c2ee/src/providers/mchose/transport.rs#L604-L638)
- LEOBOG GM3 的 2.4 GHz 接收器（`258A:0138`）与其他鼠标共用编号。匹配 Gaming MS 和 MI_01 的 FF02:0002 后，先核对型号签名和在线状态，再读取百分比。已回放公开的 65% 读数。[接口描述](https://github.com/wushuai0802/myfinder-device-battery/issues/1476) · [实机报文](https://github.com/wushuai0802/myfinder-device-battery/issues/1477)
- 华硕 ROG OMNI（`0B05:1ACE`）在同一个接收器上分别读取键鼠电量。键盘按配对型号决定电量位置，鼠标型号未知时以有效鼠标回复显示通用名称。回放使用公开配对表和模拟电量。[双设备记录](https://github.com/ferloom/Wireless-Device-Battery-Monitor/issues/428) · [接收器协议](https://github.com/ferloom/Wireless-Device-Battery-Monitor/blob/main/src/drivers/rog_omni.rs)

## 1.1.3 新增范围与限制

- 对于设备表以外、能对应到单一 USB 键鼠的设备，检查 HID 描述符中的 Battery Strength 或 Relative State of Charge。仅使用 [HidD_GetFeature](https://learn.microsoft.com/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getfeature) 读一个无歧义的电量字段。没有字段或读取失败时保留原有连接状态。不会向未知设备发厂商命令。
- 电量前的 `~` 表示由档位或电压折算。设备休眠、离线或回复无效时，沿用原有的上次读数标记。耳机接收器的读数只在进程内保留，普通耳机超过 90 秒无新值就收起。部分 BlackShark 每五分钟最多尝试一次，部分 Evision 无线键盘每十分钟最多一次。
- 对照中未查询的三个编号为 `373B:1204`（[ATK N9 Ultra 虚拟串口](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/atk_serial.cpp)）和 `1532:054E / 0550`（[Barracuda X 2022 桥接与静音风险](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/razer_headset.cpp)）。本版不占用这类串口，也不切换这两个接收器的转发模式。

## 本版查询范围

| 设备 | 查询方式 | 公开资料 |
| --- | --- | --- |
| ATK Zero L0、L1 和部分 VXE | BITMOUSE 08 查询，校验命令、长度和电量范围 | [设备及接口清单](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor#supported-devices) |
| 雷蛇鼠标 | 原有 8 款只在 MI_00 的鼠标集合上查询电量，核对事务号、命令、成功状态与异或校验 | [Windows 92% 实机报文](https://github.com/hex-dump/perihub/issues/327)、[OpenRazer 设备与事务号](https://github.com/openrazer/openrazer/blob/master/driver/razermouse_driver.c#L1621-L1725) |
| 部分罗技 Unifying、Bolt、Lightspeed | 按槽位查询 HID++ 2.0 设备类型和功能，支持 1004 和 1000 的百分比、1004 档位及 1001 放电电压，部分旧款另查 HID++ 1.0 寄存器 | [罗技协议](https://github.com/Logitech/cpg-docs/tree/master/hidpp20)、[USB 报告与接口](https://github.com/hex-dump/perihub/blob/main/docs/protocols/logitech-usb-hidpp.md)、[接收器编号](https://openlogi.org/docs/supported-devices) |
| 部分 VXE、红龙、达尔优、海咔特、钛度、Zaopin、Pulsar 等鼠标 | Compx 同接口或分离接口。校验 17 字节帧，按型号区分十档和直接百分比 | [Zaopin](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/zaopin_8k_receiver.md)、[Areson](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/areson.md) |
| 雷柏 VT3 Max、VT9 部分第二代型号和 Solakaka SM809 Pro | 只监听状态报告。设备未在监听窗口内上报时可能需要再次刷新 | [雷柏](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/rapoo.md) |
| HyperX Haste、Haste 2 部分型号，机械师 L7 Mix、EWEADN S9 系列部分型号 | 区分带编号、无编号报告和 Feature，核对连接或设备签名 | [Haste 2](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/hyperx_haste_2.md)、[机械师](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/machenike.md)、[EWEADN](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/eweadn.md) |
| 部分黑爵、EPOMAKER、狼蛛、VGN、迈从和 MonsGeek 键盘 | 按型号、接口和报文分别走 SONiX、F99 MAX、BY、M HUB 或 F7。F7 的公开帧与字段表有一字节差异，两种布局仍待实测 | [SONiX](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/pull/60)、[F99 MAX](https://git.krisgfx.com/krisgfx/Wireless-Device-Battery-Monitor/pulls/18)、[MonsGeek](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/royuan_2.4g_keyboard.md) |
| 部分迈从 K7、G3 鼠标、V9 耳机，狼蛛 A7 Pro 耳机和雷神 ML903 系列鼠标 | 根据各自接收器切换查询命令。休眠和无效报文不会更新读数 | [OpenMouse 协议说明](https://github.com/OpenMouse-Project/mouse-protocol/blob/main/docs/mchose-protocol.md)、[MyFinder 协议记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/upstream-protocols.md) |

### 按公开协议扩展的设备

| 系列举例 | 读取范围与参考 |
| --- | --- |
| 雷蛇 Viper V4 Pro、Basilisk V4 Pro | 单独匹配 MI_03、000C:0001、91 字节 Feature。[Viper V4 Pro 接口与显示值](https://github.com/wushuai0802/myfinder-device-battery/issues/3335)用于构造回放，不含原始电量包。 |
| 罗技 G735、G522、PRO X 2 等 | [G735](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/logitech_g735.cpp) 与 [Centurion](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/logitech_centurion.cpp) 分别查询功能索引。罗技键鼠的电压和档位参考 [Solaar](https://github.com/pwr-Solaar/Solaar/tree/master/lib/logitech_receiver)。 |
| 雷蛇 BlackShark、Barracuda X 2021 和 Chroma | 依据[耳机协议](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/razer_headset.cpp)分别处理 Feature、请求应答和唤醒。 |
| 赛睿 Aerox、Prime、Rival、Arctis 和 Nova | 按型号区分直接百分比、5% 档位和耳机档位。参考 [rivalcfg](https://github.com/flozz/rivalcfg) 和 [HeadsetControl](https://github.com/Sapd/HeadsetControl)。 |
| HyperX Cloud、Jabra Link 390、海盗船 VOID 和部分 Slipstream | 校验[耳机连接](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/hyperx.cpp)、[Jabra 地址和序列号](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/jabra.cpp)或[海盗船子设备编号](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/corsair.cpp)。未知的共享接收器子设备不猜类型。 |
| WLMouse、Glorious、Finalmouse、MSI、Sprime、Ninjutso、Delux、RAWM、Raigor | 分别解析 Feature、状态帧和多包回复。参考 [BatteryHub 的设备协议记录](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/tree/main/src/drivers)。 |
| ATK、VXE、VGN、达尔优、狼蛛、迈从、水月雨、RK、机械师 | 扩展部分 8K 接收器、有线充电模式、键盘和耳机，按接口、连接状态和产品名区分共用编号。参考 [MyFinder 协议记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/engine/upstream-protocols.md)与 [BatteryHub](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/tree/main/src/drivers)。 |

接收器与插线通常有不同设备路径。电乃按路径保存读数，暂时不会跨两条路径合并电量。相同接收器重新配对另一台设备后，接收器本身返回的历史数据可能无法区分。型号重名、不同固件及厂商软件占用均可能影响结果。

## 雷蛇使用 MI_00 的专用接收器

下表链接为公开 Windows 设备诊断。电乃只在同一物理设备有唯一匹配接口时发送一次电量查询。接口需为 MI_00、用途 0001:0002、输入/输出/Feature 长度 9/0/91。查询命令为 07:80，事务号 1F。有效值按 0–255 换算，零值按无读数处理，避免休眠误报。已回放 DeathAdder V3 Pro 的公开报文，其余型号复用该测试帧，尚未用电乃逐台实测。

| 鼠标 | 专用接收器 |
| --- | --- |
| DeathAdder V3 Pro | [1532:00B7](https://github.com/wushuai0802/myfinder-device-battery/issues/2845) |
| DeathAdder V4 Pro | [1532:00BF](https://github.com/wushuai0802/myfinder-device-battery/issues/3099) |
| Viper V2 Pro | [1532:00A6](https://github.com/wushuai0802/myfinder-device-battery/issues/2005) |
| Viper V3 Pro | [1532:00C1](https://github.com/wushuai0802/myfinder-device-battery/issues/2233) |
| Viper V3 Pro SE | [1532:00DF](https://github.com/wushuai0802/myfinder-device-battery/issues/2761) |
| Viper V3 HyperSpeed | [1532:00B8](https://github.com/wushuai0802/myfinder-device-battery/issues/3333) |
| Basilisk V3 Pro | [1532:00AB](https://github.com/wushuai0802/myfinder-device-battery/issues/1898) |
| Basilisk V3 X HyperSpeed | [1532:00B9](https://github.com/wushuai0802/myfinder-device-battery/issues/3229) |

## 输入设备分类

- 飞智 FS68 按完整 USB 产品名或已知短名称识别为有线键盘，保留设备上报的名称。名称中含有无线模式、接收器或其他型号后缀时，不套用这条规则。仅确认 USB 连接时显示「USB 已连接」。
- 先合并同一物理 USB 节点的接口，保留不同实例。G502 HERO 和 SE HERO 使用的 `046D:C08B` 只用于分类，不新增写入或电量查询。优先使用设备报告的具体型号。参考 [G502 HERO 设备记录](https://hex-dump.github.io/perihub/devices/logitech-g502-hero.html) 和 [SE HERO 设备记录](https://rxtx.org/device/046d-c08b-g502-se-hero-gaming-mouse)。
- DeathAdder V3 Pro 插线编号 `1532:00B6`、`1532:00C2` 和另一版接收器 `1532:00C3` 只识别连接。共用 HyperPolling 接收器 `1532:00B3` 不推断型号。编号参考 [OpenRazer 设备清单](https://github.com/openrazer/openrazer#device-support)。PRO X RAPID 使用 `046D:C35B`，参见[罗技硬件规格](https://support.logi.com/hc/en-us/articles/23628794895383-Specification-PRO-X-TKL-RAPID)。
- 使用 [Windows 平台角色](https://learn.microsoft.com/windows/win32/api/powrprof/nf-powrprof-powerdetermineplatformrole) 配合实际键盘节点判断内置键盘。USB 键盘还要符合[系统容器归属](https://learn.microsoft.com/windows-hardware/drivers/install/how-usb-devices-are-assigned-container-ids)。接收器、触摸板和不明确的键鼠复合设备不凭辅助接口推断身份。
- 本次在开发机用模拟接口和读数做回归检查。G502 HERO、笔记本键盘和拔插行为尚未在 Windows 实机验证。

## 在 Windows 上核对

1. 从托盘退出旧版，完整解压新包。双击 DenoBattery.exe，核对设备类型和厂商软件中的百分比。普通有线键鼠和内置键盘显示连接状态，支持充电读数的型号可显示电量。
2. 让无线设备休眠并刷新，确认不会因为一次空读跳到零。超过 90 秒仍无新读数时，检查上次电量标记。唤醒后刷新，核对读数恢复。
3. 若要单独测试，退出电乃并双击 Check-USB.cmd。生成的 Deno-USB.txt 位于解压目录。检查不使用历史缓存或自动启动设置，不上传报告。输入分类行列出同一设备的接口和分类结果。无电量协议表示编号未收录，接口不匹配表示编号命中但缺少唯一可用接口，无有效读数表示本次未得到可信百分比。
4. 对照检查只需 USB 编号、接口、所选协议、本次读数和设备实际电量。无需提供序列号或完整设备路径。

## 复现离线检查

```sh
python3 tools/package-win.py
dotnet run --project tools/WidgetChecks -c Release -- --package release/1.1.3
python3 tools/compare-usb.py
```
