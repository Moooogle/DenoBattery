import Delaunator from 'delaunator';
// Contour in 1/20 canvas increments; then joint and face pins. Values below
// encode geometry only. The Rive scene and the vertex weights are hand-authored.
const points=[[0,17],[3,15],[6,12],[3,11],[3,7],[5,4],[6.8,2],[6.8,0],[11,0],[11,1],[14,2],[17,5],[17,9],[19,10],[19,15],[18,20],[13,20],[8,20],[4,20],[0,20],
[7,4],[11,4],[13,4],[6,9],[10,8],[13,8],[9,11],[13,11],[16,13],[11,14],[7,14],[6,17],[10,17],[15,17],[8,6],[5,11],[4,8],[15,6],[15,9],[5,6],[10,3]];
const tri=Delaunator.from(points).triangles,bytes=[];
const inside=(x,y)=>points.slice(0,20).reduce((h,[a,b],i)=>{
 const [c,d]=points[(i+1)%20];
 return (b>y)!=(d>y)&&x<a+(y-b)*(c-a)/(d-b)?!h:h;
},false);
for(let i=0;i<tri.length;i+=3){
 let [a,b,c]=tri.slice(i,i+3),[x,y]=[0,1].map(k=>(points[a][k]+points[b][k]+points[c][k])/3);
 if(inside(x,y))bytes.push(a,c,b);
}
console.log(Buffer.from(bytes).toString('base64'),bytes.length/3);
console.log(points.map(([x,y],i)=>[i,(x-10)*62.7,(y-10)*62.7,x/20,y/20].map(v=>+v.toFixed(2)).join(' ')).join('\n'));
import sharp from 'sharp';
const buf=await sharp('../../assets/deno-normal.png').raw().toBuffer();
const out=[];
for(let y=0;y<1254;y++)for(let x=0;x<1254;x++) if(buf[(y*1254+x)*4+3]>32&&!inside(x/62.7,y/62.7))out.push([x,y]);
console.log(out.length,'outside',out.filter((_,i)=>i%Math.max(1,Math.floor(out.length/12))===0));
