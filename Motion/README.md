# 电乃 · Rive 角色

新版请看 [打哈欠、低电量与恢复，11 秒、60 fps](Preview/Deno-Alert-60.mp4)。在项目根目录运行 `rive Motion/Deno` 可用鼠标试用。源文件是 [scene.rml](Deno/scene.rml)，画板 Deno，状态机 Companion。视频由 Rive CLI 在深灰底上逐帧渲染，原画板背景透明。开头跳过约 89 秒待机，哈欠由工程自动触发。第 4.45 秒进入低电量，第 8.1 秒进入恢复。演示中的电量状态由测试指令切换。

旧版文件 `Exports/Deno.rev`、`Exports/Deno.riv`、`Preview/Deno-60.mp4` 和 `Preview/Deno.mp4` 仅供对照，均未包含本轮改动。原来的免费版 .riv 带有 Rive 启动画面，不用于正式发布。

## 数据和动作

默认画板 Deno，1294 × 1294。视图模型 Battery 的 mood 对应桌面小组件的 Mood 编号。运行时应绑定默认实例，读数变化时更新 mood。触发 pat 与点击头像共享同一段反馈。

| mood | 动作 |
|---|---|
| 0 | 正常，托腮、呼吸、眨眼，安静待机时打哈欠 |
| 1 | 低电量，先睁大眼睛、再垂向手心。红色闪电发夹和剩一格的电池保持可见，直至状态改变 |
| 2 | 恢复，睁眼、眨单眼、微笑，然后回到睁眼。播放完毕后由宿主切回 0 |
| 3 | 未知，抬眼、歪头、嘴微张 |

所有时间线按 60 fps 制作。宿主可见时各状态的渲染目标均为 60 fps，使用实际帧间隔推进动画。Windows 版的待机动作由宿主实时驱动，其他动作使用从 Rive 预渲染的 30 fps 透明序列。

正常状态下，鼠标持续离开头部区域且没有摸头操作约 90 秒，会自动打一个约 3 秒的哈欠。该时长是原型参数，计时只依据角色交互，不监控系统键鼠。手动测试可在正常待机时触发 `yawn`。低电量、恢复和未知会打断哈欠，低电量期间不接受哈欠触发。电量判断沿用 WidgetState 的规则，任一有效读数不高于 20% 时由宿主传入 1。警示图案不代表具体百分比。

头部区域接收鼠标移入、移动、离开和单击。attentive 由监听器管理。离开时视线回正。单击与 pat 触发同一个 74 帧动作，不记录点击次数，不排队。正常时闭眼，头部向掌心轻靠，两侧头发和呆毛依次回弹。睡眠时保持闭眼。接入时应在松手后区分单击和拖动，避免一次点击同时派发指针点击和 pat。

## 美术文件

- 重做拆图时生成的 `Exports/Deno.psd` 保留 1254 × 1254 原画尺寸。左右均按屏幕方向命名。19 层为一张共用底稿、每只眼睛各七个局部替换件、四种嘴型。每组只显示一个部件。正常表情拼合回读已按可见像素比对。
- Deno/assets 为带透明通道的贴图。Art/layout.json 记录偏移。正常睁眼时左右眼各有独立网格，虹膜共用第七根骨骼，限制移动范围并固定眼睑外围、眉毛和刘海。其他眼型使用原来的表情贴图。
- 肩膀、手臂、脸部和发束共享连续网格，由六根骨骼控制，固定前臂位置。摸头时以脸颊和手掌的接触点为支撑。
- Deno/scene.rml 是可修改的项目源文件。Rive CLI 1.14.1 验证通过。进入 Deno 目录运行 `rive .` 打开实时预览。

## 本地复核

从项目根目录运行以下命令。离线预览不需要登录，离屏捕获需要可用的 GPU。

```sh
mkdir -p obj
rive Motion/Deno --verify
rive inspect Motion/Deno --summary
rive Motion/Deno --commands=Motion/qa.txt
rive Motion/Deno --commands=Motion/qa-alert.txt --fit=contain --viewport=91x91
```

仅重做拆图时，在 Motion/Art 中运行 `npm ci`，再依次执行 `node prepare.mjs` 和 `node mesh.mjs`。前者会重建贴图、布局和 PSD，后者只打印三角形索引和检查结果。手工调整过的素材请先留副本。

从根目录执行 `node Motion/Art/capture-alert.mjs` 可生成 660 帧的演示指令，每次推进一帧。

```sh
rive Motion/Deno --commands=obj/DenoAlert60.txt --fit=contain --viewport=720x720
ffmpeg -framerate 60 -i obj/DenoAlert60/%04d.png -frames:v 660 -c:v libx264 -preset fast -crf 15 -pix_fmt yuv420p -movflags +faststart Motion/Preview/Deno-Alert-60.mp4
```

## Windows 版动画资源

圣诞装沿用同一份状态机和面部贴图，立绘为 `assets/deno-christmas.png`。下面两条 Node 命令末尾都追加 `--christmas`，两条 Rive 命令里的 `obj/widget-clips` 全部换为 `obj/christmas-clips`。产物以 `assets/christmas-` 开头。运行 `dotnet run --project tools/WidgetChecks -c Release -- --christmas` 可导出换装后的连续动作预览。

从项目根目录执行以下命令，使用已安装的 Rive CLI、可用的 GPU 和 Motion/Art 的 npm 依赖。从同一份 scene.rml 在黑白背景上渲染，再还原预乘透明度。待机时从 Rive 工程的 Contact and hair 网格读取顶点、三角形和骨骼权重，眼睛、头部、发梢在宿主里依次跟随面板附近的指针。每秒有一个独立关键帧，其他帧压缩存储相邻差值。

```sh
node Motion/Art/widget-clips.mjs prepare
rive obj/widget-clips/000000 --fit=contain --viewport=1294x1294 --scale=0.38 --commands=obj/widget-clips/000000/commands.txt
rive obj/widget-clips/FFFFFF --fit=contain --viewport=1294x1294 --scale=0.38 --commands=obj/widget-clips/FFFFFF/commands.txt
node Motion/Art/widget-clips.mjs pack
```

输出为 `assets/companion.bin` 与 `assets/idle.skin`，内嵌到 Windows 版。动画源工程仍保持 60 fps。切换低电量状态会优先播放告警，低电量期间不接受摸头。
