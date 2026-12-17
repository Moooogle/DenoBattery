// Extract registered facial parts from the four approved portraits. All coordinates
// are relative to the original canvas. RML is maintained separately in the editor.
import sharp from 'sharp';
import {readPsd,writePsdBuffer,initializeCanvas} from 'ag-psd';
import fs from 'node:fs';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';
process.chdir(fileURLToPath(new URL('.',import.meta.url)));
const W=1254,H=1254;
const names=['normal','low','recovered','unknown'];
const imgs=await Promise.all(names.map(async n=>{
  const {data,info}=await sharp('../../assets/deno-'+n+'.png').ensureAlpha().raw().toBuffer({resolveWithObject:true});
  assert(info.width===W&&info.height===H);return data;
}));
const dir='../Deno/assets/';
fs.mkdirSync(dir,{recursive:true});
const layers=[], manifest=[];
const clamp=v=>Math.min(1,Math.max(0,v));
const smooth=x=>clamp(x)**2*(3-2*clamp(x));
function patch(name,left,top,width,height,data,hidden=false) {
  const imageData={data:new Uint8ClampedArray(data),width,height};
  layers.push({name,left,top,imageData,hidden});
  manifest.push({name,x:left,y:top,width,height,hidden});
}
// Use the shared closed eyelid to uncover only skin behind each open eye.
// Broader masks in the bangs accommodate expressive brows in the other poses.
const boxes=[
 ['Left',410,330,165,193],['Right',575,286,179,158],['Mouth',578,507,94,85]
];
const src=imgs[0],base=Buffer.from(src);
const offset=(x,y)=>4*(y*W+x);
function edge(x,y,w,h){return smooth(Math.min(x,y,w-1-x,h-1-y)/10)}
function sample(a,x,y,c){
 const l=Math.floor(x),t=Math.floor(y),dx=x-l,dy=y-t;
 const i=offset(l,t)+c;
 return (1-dy)*((1-dx)*a[i]+dx*a[i+4])+dy*((1-dx)*a[i+4*W]+dx*a[i+4*W+4]);
}
// Measured upper lash, lower rim, closed lash at the same horizontal samples.
const profiles=[
 [[450,507,508,510],[461,493,501,507],[470,476,505,504],[480,466,506,501],[490,460,505,496],[502,454,503,491],[514,451,494,484],[525,450,486,478],[537,452,480,472],[546,455,463,467],[551,456,456,465]],
 [[610,419,419,437],[621,403,420,434],[630,391,430,431],[642,381,428,428],[655,374,422,425],[670,369,416,421],[686,366,411,416],[702,366,406,409],[714,367,402,403],[724,369,394,398],[734,372,376,394],[744,369,369,390]]
];
function at(points,x,k){
 for(let i=1;i<points.length;i++)if(x<=points[i][0]){
  const a=points[i-1],b=points[i];return a[k]+(b[k]-a[k])*clamp((x-a[0])/(b[0]-a[0]));
 }
 return points.at(-1)[k];
}
for(const [j,[side,left,top,width,height]] of boxes.entries()){
 const variants=j===2?names:[...names,'mid','narrow','shut'];
 for(const [v,variant] of variants.entries()){
  const data=Buffer.alloc(width*height*4);
  for(let y=0;y<height;y++)for(let x=0;x<width;x++){
   const X=x+left,Y=y+top,k=offset(X,Y),out=4*(y*width+x);
   const fade=edge(x,y,width,height);
   const inner=Math.min(x,y,width-1-x,height-1-y)>5;
   if(!v&&inner){
    // Pixels inside each socket are completely replaced by the selected sprite.
    base.fill(0,k,k+4);
   }
   for(let c=0;c<4;c++){
    const neutral=src[k+c];let val=neutral;
    if(v>0&&v<4) val=imgs[v][k+c];
    if(v>=4){
     const p=profiles[j],a=at(p,X,1),b=at(p,X,2),d=at(p,X,3);
     const f=[.45,.79,1][v-4],lid=a+(d-a)*f;
     const region=smooth((X-p[0][0]+5)/10)*smooth((p.at(-1)[0]-X+5)/10)*smooth((Y-a+31)/16)*smooth((Math.max(b,d)-Y+10)/9);
     const closed=imgs[1][k+c];
     const lash=sample(imgs[1],X,Y+d-lid,c);
     const skin=sample(imgs[1],X,Math.min(d-12,Y),c);
     const below=smooth((Y-lid-2)/3);
     const mid=Y<lid-10?skin:lash*(1-below)+neutral*below;
     val=neutral+(v===6?closed-neutral:mid-neutral)*region;
    }
    data[out+c]=Math.round(neutral+(val-neutral)*fade);
   }
  }
  patch(side+'_'+variant,left,top,width,height,data,v!==0);
 }
}
patch('Support',0,0,W,H,base);
layers.unshift(layers.pop());manifest.unshift(manifest.pop());
for(const {name,imageData:{data,width,height}} of layers){
 await sharp(Buffer.from(data),{raw:{width,height,channels:4}}).png().toFile(dir+name+'.png');
}
fs.writeFileSync('layout.json',JSON.stringify({width:W,height:H,layers:manifest},null,2));
initializeCanvas(()=>{throw Error('unexpected canvas')},(width,height)=>({width,height,data:new Uint8ClampedArray(width*height*4)}));
const buffer=writePsdBuffer({width:W,height:H,children:layers,imageData:{data:new Uint8ClampedArray(src),width:W,height:H}},{noBackground:true});
fs.writeFileSync('../Exports/Deno.psd',buffer);
const psd=readPsd(buffer,{useImageData:true,skipCompositeImageData:true,skipThumbnail:true});
assert.equal(psd.children.length,layers.length);
const check=Buffer.alloc(src.length);
for(const l of psd.children.filter(x=>!x.hidden)){
 const {width,height,data}=l.imageData;
 for(let y=0;y<height;y++)for(let x=0;x<width;x++){
 const i=4*(y*width+x),k=offset(x+l.left,y+l.top);
 if(data[i+3])check.set(data.subarray(i,i+4),k);
 }
}
let diff=0;for(let i=0;i<src.length;i+=4)if(src[i+3]!==check[i+3]||src[i+3]&&!src.subarray(i,i+3).equals(check.subarray(i,i+3)))diff++;
console.log('PSD layers',layers.length,'visible RGBA differences',diff);assert.equal(diff,0);
