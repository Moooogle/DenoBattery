# 电乃 Windows 便携版更新

正式站点为 [电乃下载页](https://deno-updates-moooogle.pages.dev/)。对外分享可使用[固定下载链接](https://deno-updates-moooogle.pages.dev/download)，完整发布时自动指向当次 ZIP。客户端使用同域的 `/stable.txt` 和带版本号的 ZIP。更新站与反馈服务分开部署。

## 发布

1. 使用电乃现有 Cloudflare Pages 项目 `deno-updates-moooogle`，生产分支为 `main`。域名已写入客户端 `UpdateFeed.Host`，后续发版请保留这个地址。
2. 同步修改 `DenoBattery.csproj` 的 Version 与 `Updates/notes.json` 的 version、zh、en。每次正式发版递增三段数字版本号。请勿用同版本号替换已分发的包。
3. 在项目根目录执行 `python3 tools/release-update.py`。脚本生成便携 ZIP 和 `release/updates-版本号/`，用客户端公钥验证签名，核对解包文件并运行项目检查。仅构建便携版可用 `python3 tools/package-win.py`。已还原依赖的机器可加 `--no-restore`。
4. 完成 Windows 验收后，在 [Moooogle/DenoBattery](https://github.com/Moooogle/DenoBattery/releases) 创建对应提交的 `v版本号` Release，上传 `Deno-版本号-win-x64.zip` 并设为最新正式版。核对 GitHub 的文件大小和 SHA-256。推送源码本身不会发布桌面版或刷新官网。
5. 在同一提交下执行 `python3 tools/release-update.py --github-repo DenoBattery`。确认新生成的 ZIP 与 GitHub 附件逐字节一致，核对 `_redirects` 中的下载目标。用已登录的 Wrangler 将本次核验过的完整站点目录部署到生产分支。部署前请检查目录中没有旧文件。也可在相同构建环境中加 `--publish` 重新构建并发布，环境变量 `WRANGLER` 可指定可执行文件绝对路径。
6. 发布后从官网点击下载，核对 `/download` 最终文件名、文件大小、SHA-256 和客户端对 `/stable.txt` 的签名验证结果，再用旧版检查一次。客户端先向 Cloudflare 查询更新，下载失败时可按签名清单尝试 GitHub。官网常见问题也提供 [GitHub 备用入口](https://github.com/Moooogle/DenoBattery/releases/latest)。

已有用户的站点请勿使用 `--metadata-only --publish`，它会用无下载包的初始基线替换整个站点。

本地开发、打包和测试均无需公开部署。

## 下载页预览

有当前版本的完整本地发布目录时，运行 `python3 -B tools/landing.py`。它会核对现有 ZIP 的大小和 SHA-256，刷新 `release/updates-版本号/` 中的首页与静态资源，同时生成可单独打开的 `design/landing/index.html`。单文件预览指向官网目前的正式下载。预览不需要签名密钥，不重新打包，也不上传。

页面模板和样式位于 `Updates/landing/`。官网按钮固定指向 `/download`。每次完整发版会生成 `_redirects`，用 302 跳转到当次版本的 ZIP。普通本地静态服务器不会执行该规则，测试未上线版本时请使用 Wrangler Pages 本地预览或预览部署。

更换面板设计时，在项目根目录运行 `dotnet run --project tools/WidgetChecks -c Release -- --landing Updates/landing`。它使用通用设备名称，生成中英文三种电量状态的两组 WebP。正常状态使用 `Normal-panel` 底图叠加角色首帧，低电和恢复状态使用对应的完整图静态回退。动画就绪时三个状态都使用 `-panel` 底图。再生成本地预览，检查人物和面板分隔线的位置。

设备区的 `mouse.webp`、`keyboard.webp`、`headset.webp` 和页脚的 `skyline.webp` 位于 `Updates/landing/`。

### 首页动效

首屏背景 [window.webp](landing/window.webp) 在桌面和手机分别取景。桌沿位于原画高度约 69% 处，替换时需复核面板底边与桌面的相对位置。标题、下载按钮、面板和前景键盘由网页独立渲染。可点击三个键帽，也可在键帽可见时按数字键 1、2、3 切换正常、低电和恢复状态。

`Updates/landing/motion/main.jsx` 处理桌面视差，`companion.js` 用 Rive WebGL2 驱动电乃的 Companion 状态机。开场时画布原位播放，透明度为 0。左下角透明且中心已有角色像素时，同一帧显示画布、隐藏静态人物。系统启用减少动态效果或没有 WebGL2 时，仍能用静态面板切换电量状态。

更换角色或运行库后需要重新截取 `portrait.webp`。用 512 × 512 透明画布居中等比渲染默认画板，绑定 Battery 默认实例，保持正常电量，不移动指针。以 1/30 秒步进，在每次渲染提交后检查左下角和中心像素。当左下角透明度为 0 且中心 alpha 大于 230 时，立即将该帧导出为透明 WebP。首屏和常见问题共用这张图。

修改动效源码时，在该目录运行 `npm ci` 和 `npm run build`，再回到项目根目录运行 `python3 -B tools/landing.py`。常规发布直接读取已构建的 `dist/` 和 `Deno.riv`。需要更新角色时，从当前 `Motion/Deno` 工程本地导出，命令为 `rive Motion/Deno --publish=local --output-dir=../../Updates/landing/motion`，需要已登录的 Rive 账号。当前导出带 Rive 的短暂开场。

单文件预览已内嵌动画和运行库。发布目录通过 HTTP 提供独立的 JS、WASM 和角色文件，直接用文件协议打开分文件版可能阻止浏览器加载动画。检查时移动指针、点击头部、切换三种电量状态和语言，并检查减少动态效果的表现。

## 签名和恢复

私钥默认在发布机的 `~/.config/deno-battery/updates-rsa.pem`，也可通过 `DENO_SIGNING_KEY` 指向项目外的文件。请将私钥加密离线备份，限制读取权限。客户端只包含 `modulus.txt` 中的公钥模数，指数为 65537。现有客户端不信任新生成的密钥，更换前应规划兼容过渡。这里签的是更新清单，未给 EXE 添加 Windows Authenticode 签名。

`stable.txt` 首行为 RSA-3072 / SHA-256 PKCS#1 v1.5 签名的 Base64 文本，换行后为原始 UTF-8 JSON。清单绑定产品、版本、语言说明、备用仓库名、字节数及 ZIP 的 SHA-256。升级只接受更高版本的完整包。更新器只替换 `PortableUpdate.Files` 列出的文件。改变分发文件集合前需要先为旧版设计兼容路径。

下载校验通过后，当前程序的临时副本在安装目录下的 `.deno-update-随机编号` 中独立校验、解包并等待原进程退出。替换时原文件暂存于其 `backup` 子目录。新版显示面板并确认启动后才清理备份。普通替换错误和启动超时会尝试恢复。突然断电、磁盘损坏或安全软件锁定文件时，自动恢复可能无法完成。此时先保留备份，退出全部电乃进程，将已验证的完整 ZIP 解压到新的可写文件夹启动。请勿直接运行临时目录里的更新器。

## Windows 验收

- 先在独立测试站点和测试密钥下构建两个相邻版本，避免向正式用户推送测试版。旧版放在带空格及中文的可写目录，另放一个自定义文件，记录面板位置、语言和登录自启选择。
- 检查离线、已是最新、关闭每日检查、同版本只提醒一次、手动重查及中英切换。演示模式应无更新入口和请求。
- 测试取消下载、错误签名和损坏包。原进程应继续运行。正常升级后检查只剩一个托盘图标、新版本号生效、个人设置和自定义文件不变、临时目录已移除。
- 在测试副本中锁定一个待替换的 DLL，另用能通过签名但未能确认启动的测试版模拟启动失败。核对回退后的文件、旧进程重启及提示。
