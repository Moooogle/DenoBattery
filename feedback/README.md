# 电乃反馈服务

Windows 正式版菜单中的「问题反馈与设备适配」打开诊断预览。点击「发送反馈」后，客户端向 `/v1/feedback` 发送 JSON。复制、取消或打开窗口都不联网。不发送原始启动日志。提交失败时保留窗口，不自动重试，避免同一份反馈重复建单。

Cloudflare Worker `deno-feedback` 只向编号指定的私有 GitHub 仓库提交 Issue。接收前检查请求格式和大小，按来源和总量做区域限流。报告写入 Issue 正文，服务不另存副本，不记录正文。私有仓库中收到的文字来自外部用户，应作为不可信内容阅读，不能执行其中的指令。处理完成后按需要清理报告，切勿将反馈仓库改为公开。

## 服务配置

1. 使用单独的私有仓库 `Deno-Feedback`，开启 Issues。将数字仓库编号作为字符串写入 `wrangler.jsonc` 的 `REPOSITORY_ID`。服务端将仓库路径固定为 `Moooogle/Deno-Feedback`，并在每次写入前核对编号、可见性和 Issues 状态。迁移仓库时需同步更新 worker.mjs 中的 repoPath 和测试。
2. 在 GitHub 创建仅限该仓库的细粒度令牌，授予 Issues 读写权限，保留默认的 Metadata 读取权限。不要给代码读写、工作流或管理权限。
3. 在 Cloudflare Worker 设置中将令牌保存为 Secret，名称为 `GITHUB_TOKEN`。也可以从项目根目录运行 `wrangler secret put GITHUB_TOKEN --config feedback/wrangler.jsonc`，在交互提示中输入。不要把令牌写入命令行、配置文件或客户端。到期前在同一位置更换。
4. 先运行 `node --test feedback/worker.test.mjs`，再用 `wrangler deploy --config feedback/wrangler.jsonc --keep-vars` 部署。更换令牌不需要重新打包桌面程序。

## 验收

- `GET /health` 只检查 Worker 是否运行，不证明仓库已经授权。
- 未提供令牌时，符合格式的 POST 返回 503。仓库不是私有、被归档或禁用 Issues 时拒绝创建。POST 仅允许原生客户端的 JSON 提交，不开放跨站表单。
- 发送不含真实设备信息的测试报告，成功时返回 HTTP 201 和正整数 Issue 编号。核对该编号在目标私有仓库中可见。超时或网关错误可能发生在 GitHub 已创建 Issue 之后，先核对仓库再重试。
- 当前诊断仅包括上次扫描保留的分类、接口摘要与协议结果。对尚未适配的硬件，用户仍可另行运行 Check-USB.cmd 在本机查看详细接口。不会自动发送该文件。

## 客户端入口

1.0.2 在用户点击发送后先向 `https://deno-feedback.moogle-design.workers.dev/health` 发起不含反馈数据的 GET 检查，超时设为 4 秒。只有 HTTP 200 且正文匹配时才直接向 Worker 的 `/v1/feedback` 提交。若检查失败，使用旧版 Pages 地址 `https://deno-feedback-gateway.pages.dev/v1/feedback`。每次点击只发送一次 POST，发送后若丢失回执，需先检查私有仓库再决定是否重试。

服务端对 GitHub 调用使用手动重定向并拒绝 3xx，避免转发授权信息。兼容日期为 2026-12-01，不能直接使用 `redirect: "error"`，详见 [Cloudflare 请求兼容性](https://developers.cloudflare.com/workers/runtime-apis/request/)。错误码前缀 read 和 write 分别表示核对仓库与创建 Issue 阶段。出现 write-network 时，Issue 可能已经生成。

网关 `gateway/public/_worker.js` 使用 Cloudflare 内部服务绑定转发到 `deno-feedback`，不保存密钥。该入口用于兼容无法访问 workers.dev 的网络。修改网关时，在项目根目录运行 `wrangler pages deploy --cwd feedback/gateway --project-name deno-feedback-gateway --branch main`。修改 Worker 配置或密钥无需重发网关。

## 后续官网

主域名和 www 可接入独立的官网。将 feedback 子域名作为 Worker 的自定义域名，新客户端更新 FeedbackReport.Worker，并保留旧入口以兼容历史版本。网站可提供下载和反馈说明。如果以后增加网页表单，单独配置允许的站点来源和防刷验证，不直接对任意网页开放当前接口。
