// Render the state machine one frame at a time. Skip only the quiet lead-in.
import fs from 'node:fs';
const dir = 'obj/DenoAlert60';
fs.mkdirSync(dir, {recursive:true});
const input = ['advance 5360'];
for (let frame = 0; frame < 660; frame++) {
  if (frame === 267) input.push('data mood=1');
  if (frame === 486) input.push('data mood=2');
  if (frame === 612) input.push('data mood=0');
  input.push('advance 1', 'screenshot '+dir+'/'+String(frame).padStart(4,'0')+'.png');
}
fs.writeFileSync('obj/DenoAlert60.txt',input.join('\n')+'\nquit\n');
