// Input for the official CLI only. Each recorded PNG comes from the real state machine.
import fs from 'node:fs';
const input=[];
for (let frame=0; frame<720;frame++){
  if (frame>=14 && frame<=72) {
    const t=(frame-14)/58;
    input.push('pointer move@'+Math.round(590-278*Math.cos(t*Math.PI))+','+Math.round(420-95*Math.sin(t*Math.PI)));
  }
  if(frame===77) input.push('pointer exit@1110,280');
  if(frame===132) input.push('pointer click@575,380');
  if(frame===140) input.push('pointer exit@1100,320');
  if(frame===232) input.push('data mood=1');
  if(frame===381) input.push('data mood=2');
  if(frame===505) input.push('data mood=3');
  if(frame===646) input.push('data mood=0');
  input.push('advance 1','screenshot obj/DenoFrames60/'+String(frame).padStart(4,'0')+'.png');
}
fs.mkdirSync('obj/DenoFrames60',{recursive:true});
fs.writeFileSync('obj/DenoCaptures60.txt',input.join('\n')+'\nquit\n');
