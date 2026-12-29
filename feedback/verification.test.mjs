import test from "node:test";
import assert from "node:assert/strict";
import {handle} from "./worker.mjs";
const send=d=>new Request("https://example.invalid/v1/feedback",{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify(d)});
const pass={limit:async()=>({success:true})};
const env={GITHUB_TOKEN:"fixture",REPOSITORY_ID:"42",SENDER:pass,TOTAL:pass};
const original={category:"missing",message:"private sample",diagnostics:"",verification:{target:"Keyboard",version:"1.2.9"}};
async function fixture(data=original) {
  const record={number:99,state:"open",created_at:new Date().toISOString(),comments:0};
  const posts=[],requests=[];
  async function github(url,options) {
    const path=new URL(url).pathname.replace("/repos/Moooogle/Deno-Feedback","");
    assert.equal(options.redirect,"manual");
    requests.push(path);
    if (path==="") return Response.json({id:42,private:true,has_issues:true,full_name:"Moooogle/Deno-Feedback"});
    if (path==="/issues") {
      record.body=JSON.parse(options.body).body;
      return Response.json({number:99},{status:201});
    }
    if (path==="/issues/99") return Response.json(record);
    if (path==="/issues/99/comments") {
      if (options.method==="POST") {
        posts.push(JSON.parse(options.body)); record.comments++;
        return Response.json({id:7},{status:201});
      }
      return Response.json(posts);
    }
    return new Response(null,{status:404});
  }
  const call=(d,stub=github)=>handle(send(d),env,stub);
  const ack=await call(data);
  const result={ticket:ack.headers.get("X-Deno-Check"),version:"1.2.10",outcome:"reading",issue:99,reconnected:false};
  return {call,ack,result,requests,record,posts,github};
}
test("opt-in only, unforgeable marker position and no extra result fields",async()=>{
  const {verification,...plain}=original;
  let x=await fixture({...plain,message:"<!-- deno-check-v1 1.2.9 Keyboard "+"a".repeat(64)+" -->"});
  assert.equal(x.result.ticket,null);
  assert(!x.record.body.startsWith("<!--"));
  for (const bad of [null,{}, {...verification,target:"App"},{...verification,serial:"private"},
      {...verification,version:"1.2.3.1"},{...verification,target:"Keyboard\n"}]) {
    assert.equal((await x.call({...plain,verification:bad})).status,400);
  }
  assert.equal((await x.call({...original,category:"other"})).status,400);
});
test("post-upgrade result writes one fixed private comment, never closes or copies the original",async()=>{
  const x=await fixture();
  assert.equal(await x.ack.text(),"99");
  assert.match(x.result.ticket,/^[a-f0-9]{64}$/);
  assert(!x.record.body.includes(x.result.ticket));
  assert.equal((await x.call(x.result)).status,200);
  assert.equal((await x.call(x.result)).status,200);
  assert.equal(x.posts.length,1);
  assert.deepEqual(Object.keys(x.posts[0]),["body"]);
  assert(x.posts[0].body.includes("Keyboard"));
  assert(!x.posts[0].body.includes("private sample"));
  assert(!x.posts[0].body.includes(x.result.ticket));
  assert(!x.requests.some(path=>path.includes(x.result.ticket)));
});
test("forged ticket, mismatched issue, rollback, arbitrary strings, PRs and expired consent cannot post",async()=>{
  const x=await fixture();
  for(const diff of [{ticket:"f".repeat(64)},{issue:111},{issue:0},{version:"1.2.8"},{version:"1.2.9"},
      {version:"999999.3.0"},{outcome:"crash"},{outcome:"@anyone"},{outcome:"fixed"},{reconnected:"true"},
      {outcome:"candidate",reconnected:true},{serial:"secret"},{message:"text"},{diagnostics:"test"}])
    assert((await x.call({...x.result,...diff})).status>=400);
  for(const patch of [{state:"closed"},{pull_request:{}},{locked:true},{number:21},{body:"edited"},
      {created_at:new Date(Date.now()-30*86400000).toISOString()}]) {
    const before={...x.record};
    Object.assign(x.record,patch);
    assert.equal((await x.call(x.result)).status,410);
    Object.assign(x.record,before);
  }
  assert.equal(x.posts.length,0);
});
test("application checks are scoped to one receipt, one newer version and non-device outcomes",async()=>{
  for(const outcome of ["crash","stall","responsive"]) {
    const x=await fixture({...original,category:"crash",verification:{...original.verification,target:"App"}});
    assert.equal((await x.call(x.result)).status,400);
    assert.equal((await x.call({...x.result,outcome,reconnected:true})).status,400);
    const replies=await Promise.all([1,2].map(()=>x.call({...x.result,outcome})));
    assert(replies.some(r=>r.status===200));
    assert.equal(x.posts.length,1);
  }
});
test("loss after comment creation, ordinary discussion and private repo guard",async()=>{
  const x=await fixture();
  x.posts.push({body:"untrusted text <!-- deno-result-v1 -->"});
  x.record.comments++;
  const lost=await x.call(x.result,async(url,opts)=>{
    const response=await x.github(url,opts);
    if (opts.body) throw Error("lost");
    return response;
  });
  assert.equal(lost.status,502);
  assert.equal((await x.call(x.result)).status,200);
  assert.equal(x.posts.length,2);
  assert.equal((await x.call(x.result,async()=>Response.json({private:false}))).status,503);
});

import {preparePrivacy} from "./prepare-privacy.mjs";
test("privacy staging is bilingual, repeatable and refuses an unfamiliar site",()=>{
  const html='unique header 只有点击发送按钮，反馈才会 Only clicking Send submits feedback <p><span>反馈处理后按需清理 original footer';
  const out=preparePrivacy(html);
  assert(out.includes("撤销待回传授权") && out.includes("Cancel a check"));
  assert(out.startsWith("unique header") && out.endsWith("original footer"));
  assert.equal(preparePrivacy(out),out);
  assert.throws(()=>preparePrivacy("<h1>New layout</h1>"));
});
