// Render from the production copy. Never edit a working website or deploy here.
import {readFileSync} from "node:fs";
import {pathToFileURL} from "node:url";

export function preparePrivacy(html) {
  const note = '<p data-deno="verification-v1"><span>更新后验证另行授权，每次默认关闭。勾选并发送后，电乃可在 30 天内升级到新版时，利用日常扫描或界面响应在本机验证这条反馈。电乃会经 Cloudflare 向原私有反馈自动补充一次结果，包括反馈编号、版本、验证对象类别和状态。回传使用本单随机凭据，不附带设备标识、具体电量、日志或原始报文。断网后会重试。凭据和用于本机匹配的摘要由 Windows 加密保存，回传完成或撤销后删除，过期后在下次检查或启动时清理。回传前可在反馈窗口选择「撤销待回传授权」。已送达的内容按下方方式申请删除。</span><span lang="en">Post-update verification is optional and off for every report. If you opt in and send, Deno can use routine scans or app responsiveness after an upgrade within 30 days. A single result goes via Cloudflare to the original private report with its number, versions, target category and status. The check uses a random per-report credential and sends no device identifier, battery value, logs or raw reports. Failed deliveries may retry. Windows encrypts the local credential and matching digest. Deno deletes them after delivery or cancellation and clears expired records on the next check or launch. Choose “Cancel a check” in Feedback before delivery. For data already delivered, see deletion below.</span></p>';
  if (html.includes(note)) return html;
  const anchor = "<p><span>反馈处理后按需清理";
  if (html.split(anchor).length!==2 || html.includes('data-deno="verification-v1"') ||
      !html.includes("Only clicking Send submits feedback") || !html.includes("只有点击发送按钮，反馈才会"))
    throw Error("Privacy copy has changed. Review both languages before publishing.");
  return html.replace("只有点击发送按钮，反馈才会","点击发送按钮后，本次反馈会")
    .replace("Only clicking Send submits feedback","Clicking Send submits this report")
    .replace(anchor,note+"\n"+anchor);
}
if (process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href)
  process.stdout.write(preparePrivacy(readFileSync(process.argv[2],"utf8")));
