// Do not log request bodies, client addresses, or upstream responses.
import {enroll,validResult,verify} from "./verification.mjs";
const categories = new Map([
  ["identity", "设备识别异常"], ["missing", "无法读取电量"], ["level", "电量不准确"],
  ["crash", "程序异常"], ["other", "建议与其他问题"]
]);
const limit = 24576;
function response(status, text = "") {
  return new Response(text, {status, headers: {"Cache-Control":"no-store", "Content-Type":"text/plain; charset=utf-8"}});
}
async function readBody(req) {
  if (!req.body) return null;
  const reader = req.body.getReader();
  const bytes = new Uint8Array(limit);
  let offset = 0;
  for (;;) {
    const {done, value} = await reader.read();
    if (done) break;
    if (offset + value.length > limit) {
      await reader.cancel();
      return null;
    }
    bytes.set(value, offset);
    offset += value.length;
  }
  return JSON.parse(new TextDecoder("utf-8", {fatal:true}).decode(bytes.subarray(0, offset)));
}
function literal(value) {
  // Untrusted text must not turn into mentions, links, embeds or issue commands.
  return "    " + value.trim().replaceAll("@", "＠").replace(/[\r\n]+/g,"\n    ");
}
export function issue(data) {
  if (!data || !categories.has(data.category) || typeof data.message !== "string" ||
      typeof data.diagnostics !== "string" || data.message.length > 1200 ||
      data.diagnostics.length > 10000 || Object.keys(data).length !== 3 ||
      /[\x00-\x08\x0b\x0c\x0e-\x1f\x7f\u2028\u2029\u202a-\u202e\u2066-\u2069]/.test(data.message+data.diagnostics))
    return null;
  const model = data.diagnostics.match(/^panel (?:Mouse|Keyboard) .*?model=(Razer DeathAdder V3 Pro|PRO X RAPID|G502 (?:SE )?HERO)$/m)?.[1];
  return {
    title: "[电乃] " + categories.get(data.category) + (model ? " · " + model : ""),
    body: "### 用户说明\n\n" + literal(data.message || "未填写") +
      "\n\n### 设备诊断\n\n" + literal(data.diagnostics || "未附带")
  };
}
// Map failures to fixed codes. Never echo upstream messages or authorization data.
async function githubFailure(stage, result) {
  if (result.status === 429 || result.headers.get("x-ratelimit-remaining") === "0" ||
      result.headers.has("retry-after")) return response(429, "upstream-limit");
  if (result.status === 403) {
    const error = await result.json().catch(() => null);
    if (/^Resource not accessible by (personal access token|integration)/i.test(error?.message ?? ""))
      return response(503, stage + "-permission");
  }
  return response(stage === "read" ? 503 : 502, stage + "-" + result.status);
}
export async function handle(req, env, upstream = (url, init) => fetch(url, init)) {
  const url = new URL(req.url);
  if (url.pathname === "/health" && req.method === "GET") {
    const health = response(200,"Deno Feedback v1");
    health.headers.set("X-Deno-Verification", "1");
    return health;
  }
  if (url.pathname !== "/v1/feedback") return response(404);
  if (req.method !== "POST") return response(405);
  if (req.headers.has("origin") || req.headers.get("content-type")?.split(";")[0].trim().toLowerCase() !== "application/json")
    return response(415);
  if (Number(req.headers.get("content-length")) > limit) return response(413);
  if (!env.GITHUB_TOKEN || !/^[1-9][0-9]+$/.test(env.REPOSITORY_ID || "")) return response(503, "offline");
  const sender = req.headers.get("CF-Connecting-IP") || "local";
  if (!(await env.SENDER.limit({key:sender})).success) return response(429);
  let data;
  try { data = await readBody(req); } catch { return response(400); }
  const followup = validResult(data);
  const consent = data?.verification ? await enroll(data) : null;
  const payload = followup ? null : issue(consent?.report ?? data);
  if (!followup && !payload) return response(400);
  if (consent) payload.body = consent.marker + payload.body;
  if (!(await env.TOTAL.limit({key:"issues"})).success) return response(429);
  const headers = {Authorization:"Bearer " + env.GITHUB_TOKEN, "User-Agent":"Deno-Feedback",
    Accept:"application/vnd.github+json", "Content-Type":"application/json"};
  // Compatibility date 2026-12-01 rejects redirect "error". Manual returns a
  // 3xx without forwarding credentials. Both calls below reject such responses.
  const github = (path,options) => upstream("https://api.github.com" + path,
    {headers, redirect:"manual", signal:AbortSignal.timeout(7000), ...options});
  // Pin the immutable repository ID and re-check visibility on every submission.
  const repoPath = "/repos/Moooogle/Deno-Feedback";
  let meta;
  try { meta = await github(repoPath); } catch { return response(502, "read-network"); }
  if (!meta.ok) return githubFailure("read", meta);
  const repo = await meta.json().catch(() => null);
  if (!repo) return response(502, "read-format");
  if (String(repo.id) !== env.REPOSITORY_ID || repo.private !== true || !repo.has_issues ||
      repo.archived || "/repos/" + repo.full_name !== repoPath) return response(503, "repository-guard");
  if (followup) return verify(data,github,repoPath,response,githubFailure);
  let result;
  try { result = await github(repoPath + "/issues", {method:"POST", body:JSON.stringify(payload)}); }
  catch { return response(502, "write-network"); }
  if (result.status !== 201) return githubFailure("write", result);
  const {number} = await result.json().catch(() => ({}));
  if (!Number.isSafeInteger(number) || number<=0) return response(502, "write-format");
  const receipt = response(201,String(number));
  if (consent) receipt.headers.set("X-Deno-Check",consent.ticket);
  return receipt;
}
export default {async fetch(req, env) {
  try { return await handle(req, env); } catch { return response(502, "gateway"); }
}};
