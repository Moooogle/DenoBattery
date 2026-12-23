// Run from repository root. Capture the actual Companion state machine on two
// mattes so the Windows layered window can composite its premultiplied pixels.
import fs from 'node:fs';
import sharp from 'sharp';
import {deflateSync} from 'node:zlib';
const christmas=process.argv.includes('--christmas');
const root=christmas?'obj/christmas-clips':'obj/widget-clips', side=164;
const prefix=christmas?'assets/christmas-':'assets/';
let scene=fs.readFileSync('Motion/Deno/scene.rml','utf8');
if(christmas){
  // Allow the pompom and folded hat to move with the head. Keep the inner
  // pins (including the face and the hands) and all animation curves intact.
  const contour=new Map([[4,[.12,.35,4]],[5,[.22,.18,3]],[6,[.30,.08,3]],
    [7,[.34,0,3]],[8,[.55,0,3]],[9,[.69,0,3]],[10,[.80,.08,3]],
    [11,[.91,.20,3]],[12,[.88,.45,5]],[15,[.93,1,1]]]);
  let index=0;
  const bodyStart=scene.indexOf('<Mesh name="Contact and hair"');
  scene=scene.slice(0,bodyStart)+scene.slice(bodyStart).replace(/<ContourMeshVertex [^>]+><Weight [^>]+\/><\/ContourMeshVertex>/g,vertex=>{
    const point=contour.get(index++);
    if(!point) return vertex;
    const [u,v,bone]=point;
    const pos=t=>((t-.5)*1254).toFixed(3);
    return `<ContourMeshVertex x="${pos(u)}" y="${pos(v)}" u="${u}" v="${v}"><Weight indices="${bone}" values="255"/></ContourMeshVertex>`;
  });
  if(index!==20) throw Error('Unexpected contour');
}
const clips=[
  ['Pat',39,['data pat=1']], ['Yawn',102,['data yawn=1']],
  ['Low',194,['data mood=1']], ['Recovered',65,['data mood=2']],
  ['Curious',85,['data mood=3']]
];
const file=(dir,name,i)=>dir+'/'+name+i+'.png';
if(process.argv[2]==='prepare'){
  for(const color of ['000000','FFFFFF']){
    const dir=root+'/'+color;
    fs.mkdirSync(dir,{recursive:true});
    fs.cpSync('Motion/Deno/assets',dir+'/assets',{recursive:true});
    fs.copyFileSync('Motion/Deno/rive.yaml',dir+'/rive.yaml');
    if(christmas){
      const art=sharp('assets/deno-christmas.png');
      const {width,height}=await art.metadata();
      if(width!==1254||height!==1254) throw Error('Unexpected costume dimensions');
      if(color==='000000') await art.clone().resize(418,418).png().toFile(prefix+'idle.png');
      const sockets=JSON.parse(fs.readFileSync('Motion/Art/layout.json')).layers
        .filter(l=>l.name.endsWith('_normal')).map(l=>({left:l.x+6,top:l.y+6,blend:'dest-out',
          input:{create:{width:l.width-12,height:l.height-12,channels:4,background:'#ffffff'}}}));
      await art.composite(sockets).png().toFile(dir+'/assets/Support.png');
    }
    fs.writeFileSync(dir+'/scene.rml',scene.replace('  </Artboard>',
      '<Shape x="647" y="647"><Rectangle width="1300" height="1300"/><Fill><SolidColor colorValue="FF'+color+'"/></Fill></Shape></Artboard>'));
    const commands=['advance 468']; // idle is now driven by the desktop rig
    function capture(name,count,init){
      commands.push(...init);
      for(let i=0;i<count;i++) commands.push('advance 2','screenshot '+file(dir,name,i));
    }
    for(const clip of clips) capture(...clip);
    fs.writeFileSync(dir+'/commands.txt',commands.join('\n')+'\nquit\n');
  }
  process.exit();
}
// Keep the same triangle order, UVs and two-bone skin weights as the Rive rig.
const [,triangles,body]=scene.match(/<Mesh name="Contact and hair" triangleIndexBytes="([^"]+)">([\s\S]+?)<Skin /);
const indices=Buffer.from(triangles,'base64');
const vertices=[...body.matchAll(/Vertex [^>]*u="([^"]+)" v="([^"]+)"><Weight indices="(\d+)" values="(\d+)"/g)];
if(vertices.length!==41 || indices.length%3 || Math.max(...indices)>=vertices.length) throw Error('Unexpected Rive rig');
const mesh=Buffer.alloc(4+vertices.length*12);
mesh.writeInt32LE(vertices.length);
for(const [i,[,u,v,joints,weights]] of vertices.entries()){
  const p=4+i*12;
  mesh.writeFloatLE(+u,p); mesh.writeFloatLE(+v,p+4);
  mesh.writeUInt16LE(+joints,p+8); mesh.writeUInt16LE(+weights,p+10);
}
fs.writeFileSync(prefix+'idle.skin',Buffer.concat([mesh,indices]));
const rgb=path=>sharp(path).removeAlpha().resize(side,side).raw().toBuffer();
const bytes=[];
function integer(x){const b=Buffer.alloc(4); b.writeInt32LE(x); bytes.push(b);}
for(const [name,count] of clips){
  console.log(name,count);
  integer(count);
  let prev;
  for(let i=0;i<count;i++){
    const [black,white]=await Promise.all(['000000','FFFFFF'].map(c=>rgb(file(root+'/'+c,name,i))));
    if(black[0]!==0||white[0]!==255) throw Error('matte');
    const pixels=Buffer.alloc(side*side*4);
    for(let p=0,j=0;p<black.length;p+=3,j+=4){
      const alpha=Math.max(0,Math.min(255,255-Math.round((white[p]-black[p]+white[p+1]-black[p+1]+white[p+2]-black[p+2])/3)));
      pixels[j]=Math.min(alpha,black[p+2]); pixels[j+1]=Math.min(alpha,black[p+1]);
      pixels[j+2]=Math.min(alpha,black[p]); pixels[j+3]=alpha;
    }
    const full=pixels;
    if(i%30===0) prev=Buffer.alloc(full.length);
    const delta=Buffer.alloc(full.length);
    for(let k=0;k<full.length;k++){
      if(Math.abs(full[k]-prev[k])<=1) full[k]=prev[k];
      delta[k]=full[k]-prev[k];
    }
    prev=full;
    const packed=deflateSync(delta);
    integer(packed.length); bytes.push(packed);
  }
}
fs.writeFileSync(prefix+'companion.bin',Buffer.concat(bytes));
