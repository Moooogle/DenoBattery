// One private issue, one opt-in, one result. No raw diagnostics on this path.
const version = /^(?:0|[1-9]\d{0,4})(?:\.(?:0|[1-9]\d{0,4})){2}$/;
const devices = ["Mouse","Keyboard","Earbuds","Gamepad"];
const outcomes = new Map([
  ["candidate","面板出现同类设备，不能确认是原设备"], ["reading","面板有当前读数"], ["changed","面板读数发生变化"],
  ["noLevel","面板无当前百分比"], ["hidden","设备未入选面板"], ["intermittent","面板读数间歇缺失"],
  ["band","仅档位或估算值"], ["unconfirmed","未能确认原设备"],
  ["jump","相邻读数变化较大，需要核对来源"],
  ["responsive","观察期间界面有响应"], ["stall","疑似界面无响应"], ["crash","记录到未处理异常"]
]);
const validVersion = v => typeof v==="string" && version.test(v) && v.split(".").every(x=>Number(x)<=65535);
const exact = (o, keys) => o && typeof o==="object" && Object.keys(o).length===keys.length &&
  keys.every(k=>Object.hasOwn(o,k));
function newer(a,b) {
  const parts = b.split(".").map(Number);
  for (const [i,n] of a.split(".").map(Number).entries()) if (n!==parts[i]) return n>parts[i];
  return false;
}
function hex(bytes) {
  return Array.from(bytes,b=>b.toString(16).padStart(2,"0")).join("");
}
async function digest(ticket) {
  return hex(new Uint8Array(await crypto.subtle.digest("SHA-256",new TextEncoder().encode(ticket))));
}
export async function enroll(data) {
  if (!exact(data,["category","message","diagnostics","verification"])) return null;
  const {verification:v,...report}=data;
  if (!exact(v,["target","version"]) || !validVersion(v.version) ||
      !(data.category==="crash" ? v.target==="App" :
        ["missing","level","identity"].includes(data.category) && devices.includes(v.target))) return null;
  const ticket = hex(crypto.getRandomValues(new Uint8Array(32)));
  const marker = "<!-- deno-check-v1 "+v.version+" "+v.target+" "+await digest(ticket)+" -->\n";
  return {report,marker,ticket};
}
export function validResult(d) {
  return exact(d,["issue","ticket","version","outcome","reconnected"]) &&
    Number.isSafeInteger(d.issue) && d.issue>0 && d.issue<1e10 &&
    typeof d.ticket==="string" && /^[a-f0-9]{64}$/.test(d.ticket) &&
    validVersion(d.version) && outcomes.has(d.outcome) && typeof d.reconnected==="boolean";
}
const pending = new Set();
export async function verify(d,github,repoPath,response,failure) {
  const path = repoPath+"/issues/"+d.issue;
  if (pending.has(path)) return response(429);
  pending.add(path);
  try {
    const info = await github(path);
    if (info.status===404) return response(410);
    if (!info.ok) return failure("read",info);
    const original = await info.json();
    const match = /^<!-- deno-check-v1 ([0-9.]+) (Mouse|Keyboard|Earbuds|Gamepad|App) ([a-f0-9]{64}) -->\r?\n/.exec(original.body);
    const age = Date.now()-Date.parse(original.created_at);
    if (!match || original.pull_request || original.number!==d.issue || original.state!=="open" ||
        original.locked || !(age>=0 && age<30*86400000) || !validVersion(match[1]) ||
        !newer(d.version,match[1]) || match[3]!==await digest(d.ticket)) return response(410);
    const app = match[2]==="App";
    if (app!==["responsive","stall","crash"].includes(d.outcome) ||
        (d.reconnected && (app || match[2]==="Gamepad" ||
          !["reading","changed","intermittent"].includes(d.outcome)))) return response(400);
    const tag = "<!-- deno-result-v1 -->";
    // Recheck even after a lost receipt. Do not append to a truncated discussion.
    const prior = await github(path+"/comments?per_page=100");
    if (!prior.ok) return failure("read",prior);
    const comments = await prior.json();
    if (!Array.isArray(comments) || comments.length<original.comments) return response(503);
    if (comments.some(c=>c.body?.startsWith(tag))) return response(200,"recorded");
    if (comments.length>=100) return response(409);
    const body = tag+"\n用户自愿回传的更新后观察结果\n\n"+
      match[1]+" → "+d.version+" · "+match[2]+" · "+outcomes.get(d.outcome)+
      (d.reconnected ? " · 重新出现后恢复显示电量" : "")+
      "\n\n此记录仅供核对。读数变化不能证明准确，观察期内未复现也不能单独证明问题已解决。";
    const result = await github(path+"/comments",{method:"POST",body:JSON.stringify({body})});
    return result.status===201 ? response(200,"recorded") : failure("write",result);
  } catch { return response(502,"verification-network"); }
  finally { pending.delete(path); }
}
