import { mountCompanion } from './companion.js';

const motion = matchMedia('(prefers-reduced-motion: reduce)');
const scene = document.querySelector('.scene');
const canvas = document.getElementById('companion');
const hero = document.querySelector('.masthead');
let companion;
let pending = false;

// Only the room moves. Keep the panel and pointer hit targets anchored.
function pan(event) {
  if (motion.matches || event.pointerType === 'touch') return;
  const box = hero.getBoundingClientRect();
  const x = (event.clientX - box.left) / box.width - 0.5;
  const y = (event.clientY - box.top) / box.height - 0.5;
  scene.style.transform = 'translate3d(' + (-x * 2) + '%, ' + (-y * .8) + '%, 0)';
}
function center() { scene.style.transform = ''; }
hero.addEventListener('pointermove', pan, {passive:true});
hero.addEventListener('pointerleave', center);
window.addEventListener('blur', center);
new IntersectionObserver(([entry]) => {
  hero.classList.toggle('offscreen', !entry.isIntersecting);
}).observe(hero);

function setup() {
  center();
  if (companion) companion.sync();
  else if (!motion.matches && !pending && canvas.getContext('webgl2', {alpha: true, premultipliedAlpha:true, antialias:false, depth:false, stencil:true})) {
    pending = true;
    mountCompanion(canvas, hero, motion)
      .then(controller => { companion = controller; controller.sync(); })
      .catch(error => console.warn('Deno: using the static widget.', error))
      .finally(() => { pending = false; });
  }
}
// Give the static widget a paint before starting WebGL and decoding the export.
requestAnimationFrame(() => requestAnimationFrame(() => {
  motion.addEventListener('change', setup);
  setup();
}));
