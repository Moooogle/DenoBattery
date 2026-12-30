import test from "node:test";
import assert from "node:assert/strict";
import {handle, issue} from "./worker.mjs";
const url = "https://example.org/v1/feedback";
const valid = {category:"identity",message:"@test\n![x](http://example.com)",diagnostics:"panel Mouse 1532:00B6 model=Razer DeathAdder V3 Pro"};
const send = (data=valid) => new Request(url,{method:"POST",headers:{"Content-Type":"application/json; charset=utf-8"},body:JSON.stringify(data)});
const ok = {limit: async () => ({success:true})};
const env = {GITHUB_TOKEN:"fixture", REPOSITORY_ID:"23", SENDER:ok, TOTAL:ok};
const info = {private:true,id:23,has_issues:true,full_name:"Moooogle/Deno-Feedback"};
test("health advertises verification without changing the legacy body or contacting GitHub",async()=>{
  const r=await handle(new Request(new URL("/health",url)),{},()=>assert.fail());
  assert.equal(r.status,200);
  assert.equal(r.headers.get("X-Deno-Verification"),"1");
  assert.equal(await r.text(),"Deno Feedback v1");
});
test("optional diagnostics work without a description and are absent after revocation",()=>{
  const diagnostics = "0C45:FEFE  FF60:0061  33/33/0  MI_03\r\n" +
    "0C45:FEFE  Sonix  无有效读数 / no valid reply  reply=Rejected bytes=33 issue=NoValue";
  const withData = issue({category:"missing",message:"",diagnostics});
  assert.equal(withData.title,"[电乃] 无法读取电量");
  assert(withData.body.includes("未填写"));
  assert(withData.body.includes("MI_03\n    0C45:FEFE"));
  assert(withData.body.includes("reply=Rejected bytes=33 issue=NoValue"));
  const plain = issue({category:"missing",message:"读不到电量",diagnostics:""});
  assert(plain.body.includes("未附带"));
  assert(!plain.body.includes("0C45:FEFE"));
});
test("private issue only, untrusted content literal",async()=>{
  const calls = [];
  const res = await handle(send(),env,async (url,init)=>{
    calls.push(url);
    if (!init.body) return Response.json(info);
    const data = JSON.parse(init.body);
    assert.equal(data.title,"[电乃] 设备识别异常 · Razer DeathAdder V3 Pro");
    assert(!data.body.includes("@test"));
    assert(data.body.includes("\n    ![x]"));
    return Response.json({number:5},{status:201});
  });
  assert.deepEqual(calls,["https://api.github.com/repos/Moooogle/Deno-Feedback","https://api.github.com/repos/Moooogle/Deno-Feedback/issues"]);
  assert.equal(res.status,201);
  assert.equal(await res.text(),"5");
});
test("private repository guard",async()=>{
  for (const change of [{private:false},{id:24},{archived:true},{has_issues:false},{full_name:"example/public"}]) {
    const res = await handle(send(),env,async (_,init)=>{
      assert(!init.body);
      return Response.json({...info,...change});
    });
    assert.equal(res.status,503);
  }
});
test("fail closed, size limit, throttling and malformed payloads",async()=>{
  assert.equal((await handle(send(),{})).status,503);
  assert.equal((await handle(send(),{...env,SENDER:{limit:async()=>({success:false})}})).status,429);
  for (const x of [{user:"x"},{message:"x".repeat(1201)},{category:"constructor"},{diagnostics:null},{message:"\u202e"}])
    assert.equal((await handle(send({...valid,...x}),env)).status,400);
  assert.equal((await handle(send({...valid,message:"x".repeat(30000)}),env)).status,400);
  const r=send(); r.headers.set("origin","https://example.org");
  assert.equal((await handle(r,env)).status,415);
  assert(!issue({...valid, diagnostics:""}).body.includes("Razer"));
});
test("no confirmation for failed writes",async()=>{
  const res = await handle(send(),env,async (_,opts)=>opts.body?new Response("secret",{status:422}):Response.json(info));
  assert.equal(res.status,502);
  assert.equal(await res.text(),"write-422");
});
test("distinguish missing issue permission from throttling without revealing raw responses",async()=>{
  for (const [headers,status,body] of [[{},503,"write-permission"],[{"x-ratelimit-remaining":"0"},429,"upstream-limit"]]) {
    const res=await handle(send(),env,async (_,opts)=>opts.body?
      Response.json({message:"Resource not accessible by personal access token",secret:"fixture"},{status:403,headers}):
      Response.json(info));
    assert.equal(res.status,status);
    assert.equal(await res.text(),body);
  }
});
test("distinguish network failure before write from uncertain delivery",async()=>{
  for(const stage of ["read","write"]){
    const res=await handle(send(),env,async (_,opts)=>{
      if(stage==="read" || opts.body) throw Error("private");
      return Response.json(info);
    });
    assert.equal(res.status,502);
    assert.equal(await res.text(),stage+"-network");
  }
});
test("reject redirects without forwarding credentials on either GitHub call", async () => {
  for (const stage of ["read","write"]) {
    let calls = 0;
    const res = await handle(send(),env,async (url,options) => {
      ++calls;
      assert.equal(options.redirect,"manual");
      assert.equal(new URL(url).origin,"https://api.github.com");
      if (stage==="write" && !options.body) return Response.json(info);
      return Response.redirect("https://example.org/redirect",307);
    });
    assert.equal(calls,stage==="read" ? 1 : 2);
    assert.equal(await res.text(),stage+"-307");
  }
});
