// Run from repository root. Capture the actual Companion state machine on two
// mattes so the Windows layered window can composite its premultiplied pixels.
import fs from 'node:fs';
import sharp from 'sharp';
import {deflateSync} from 'node:zlib';
const root='obj/widget-clips', side=164;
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
    const scene=fs.readFileSync('Motion/Deno/scene.rml','utf8');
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
const scene=fs.readFileSync('Motion/Deno/scene.rml','utf8');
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
fs.writeFileSync('assets/idle.skin',Buffer.concat([mesh,indices]));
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
fs.writeFileSync('assets/companion.bin',Buffer.concat(bytes));
