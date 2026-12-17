import Rive from '@rive-app/webgl2-advanced';

async function bytes(url) {
  if (url.startsWith('data:')) {
    const raw = atob(url.slice(url.indexOf(',') + 1));
    const out = new Uint8Array(raw.length);
    for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
    return out;
  }
  const response = await fetch(url);
  if (!response.ok) throw new Error('Missing animation asset: ' + response.status);
  return new Uint8Array(await response.arrayBuffer());
}

export async function mountCompanion(canvas, hero, motion) {
  const [rive, source] = await Promise.all([
    bytes(canvas.dataset.wasm).then(data => Rive({wasmBinary:data.buffer})),
    bytes(canvas.dataset.riv)
  ]);
  const file = await rive.load(source, undefined, false);
  const art = file.defaultArtboard();
  const state = new rive.StateMachineInstance(art.stateMachineByName('Companion'), art);
  const vm = file.viewModelByName('Battery').defaultInstance();
  state.bindViewModelInstance(vm);
  const mood = vm.number('mood');
  const pat = vm.trigger('pat');
  const turn = art.node('Reaction');
  const neck = art.node('Nuzzle');
  const face = art.node('Cheek contact');
  const near = art.node('Near lock lag');
  const far = art.node('Far lock lag');
  const curl = art.node('Curl lag');
  const renderer = rive.makeRenderer(canvas, false);
  const widget = canvas.closest('.widget');
  const tap = widget.querySelector('.pat');
  const controls = Array.from(hero.querySelectorAll('.switch button'));
  const frames = Array.from(widget.querySelectorAll('[data-panel]'));
  const sheets = await Promise.all(frames.map(async frame => {
    const bg = new Image();
    bg.src = frame.dataset.panel;
    await bg.decode();
    return bg;
  }));
  const original = frames.map(frame => frame.src);
  // The exported intro is opaque. Keep the canvas under the poster until
  // the background has cleared and the portrait itself has been drawn.
  const gl = canvas.getContext('webgl2');
  const corner = new Uint8Array(4);
  let nextCheck = 0;
  function showPortrait(now) {
    if (now < nextCheck) return;
    nextCheck = now + 100;
    gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, corner);
    if (corner[3] !== 0) return;
    gl.readPixels(canvas.width >> 1, canvas.height >> 1, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, corner);
    if (corner[3] > 230) display(true);
  }
  let visible = false, raf = 0, last = 0, live = false, lost = false;
  let x = 0, y = 0, gazeX = 0, gazeY = 0, headX = 0, headY = 0, hair = 0;
  let inside = false, tracking = false, centerX, centerY, radius;
  const measure = () => {
    const box = canvas.getBoundingClientRect();
    centerX = box.left + box.width * 0.47;
    centerY = box.top + box.height * 0.33;
    radius = Math.max(1, box.width * 0.42);
    const pixels = Math.max(1, Math.ceil(box.width * 2));
    if (canvas.width !== pixels) canvas.width = canvas.height = pixels;
  };
  const point = event => {
    if (!visible || motion.matches || event.pointerType === 'touch') return;
    const dx = event.clientX - centerX, dy = event.clientY - centerY;
    const distance = Math.hypot(dx, dy, radius);
    inside = true;
    x = dx / distance;
    y = dy / distance;
  };
  const rest = () => { inside = false; x = y = 0; };
  const select = () => {
    mood.value = controls.findIndex(button => button.getAttribute('aria-pressed') === 'true');
  };
  const display = active => {
    if (active === live) return;
    live = active;
    frames.forEach((frame,i) => { frame.src = active ? sheets[i].src : original[i]; });
    widget.classList.toggle('live', active);
    tap.hidden = !active;
  };
  const run = () => visible && !motion.matches && !document.hidden && !lost;
  function frame(now) {
    raf = 0;
    if (!run()) { sync(); return; }
    raf = rive.requestAnimationFrame(frame);
    if (last && now - last < 1000 / 30 - 1) return;
    const dt = last ? Math.min(0.09, (now - last) / 1000) : 1 / 30;
    last = now;
    const follow = (value, target, tau) => value + (target - value) * (1 - Math.exp(-dt / tau));
    const awake = live && mood.value !== 1;
    gazeX = follow(gazeX, awake ? x : 0, 0.052);
    gazeY = follow(gazeY, awake ? y : 0, 0.052);
    headX = follow(headX, awake ? x : 0, 0.155);
    headY = follow(headY, awake ? y : 0, 0.155);
    hair = follow(hair, headX, 0.19);

    // Project the full hero onto the rig's elliptical 724 × 640 pointer listener.
    if (inside && awake) {
      state.pointerMove(625 + gazeX * 340, 421 + gazeY * 298, 0);
      tracking = true;
    } else if (tracking) {
      state.pointerExit(0, 0, 0);
      tracking = false;
    }
    // Offset unkeyed channels so the authored pat, blink and warning keep their timelines.
    // Rotate the head around the cheek. The shoulder and arm use separate bones.
    const tilt = headX * 0.072 + headY * 0.012;
    const c = Math.cos(tilt), s = Math.sin(tilt);
    turn.rotation = tilt;
    face.x = 475 * c + 550 * s + headX * 14;
    neck.y = 550 * c - 475 * s - 550 + headY * 18;
    near.rotation = far.rotation = (headX - hair) * 0.10;
    curl.x = 76 + 24 * (hair - headX);
    state.advanceAndApply(dt);
    renderer.clear();
    renderer.save();
    renderer.align(rive.Fit.contain, rive.Alignment.center,
      { minX:0, minY:0, maxX:canvas.width, maxY:canvas.height }, art.bounds);
    art.draw(renderer);
    renderer.restore();
    renderer.flush();
    if (!live) showPortrait(now);
  }
  function sync() {
    if (motion.matches || lost) display(false);
    if (run()) {
      if (!raf) {
        measure();
        select();
        raf = rive.requestAnimationFrame(frame);
      }
    } else {
      if (raf) rive.cancelAnimationFrame(raf);
      raf = last = 0;
      rest();
    }
  }
  new ResizeObserver(measure).observe(widget);
  new IntersectionObserver(entries => {
    visible = entries[0].isIntersecting;
    sync();
  }).observe(widget);
  controls.forEach(button => button.addEventListener('click',select));
  tap.addEventListener('click', () => pat.trigger());
  hero.addEventListener('pointermove', point, {passive:true});
  hero.addEventListener('pointerleave', rest);
  window.addEventListener('blur',rest);
  window.addEventListener('scroll', () => { if (visible) measure(); }, {passive:true});
  document.addEventListener('visibilitychange', sync);
  canvas.addEventListener('webglcontextlost', () => { lost = true; sync(); });
  return {sync};
}
