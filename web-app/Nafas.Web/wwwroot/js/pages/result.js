import { gsap } from '../core/vendor.js';
import { prefersReduced } from '../core/motion.js';
import { isRtl } from '../core/i18n.js';

// ---- before/after slider: range input (keyboard + touch) and dragging on the image itself
const stage = document.querySelector('[data-compare]');
const range = document.querySelector('[data-compare-range]');

if (stage && range) {
  const set = (v) => stage.style.setProperty('--pos', String(v));
  set(range.value);
  range.addEventListener('input', () => set(range.value));

  let dragging = false;
  const fromPointer = (e) => {
    const r = stage.getBoundingClientRect();
    let p = ((e.clientX - r.left) / r.width) * 100;
    if (isRtl) p = 100 - p;                       // the slider measures from the inline-start edge
    p = Math.max(0, Math.min(100, p));
    range.value = String(Math.round(p));
    set(range.value);
  };
  stage.addEventListener('pointerdown', (e) => { dragging = true; stage.setPointerCapture(e.pointerId); fromPointer(e); });
  stage.addEventListener('pointermove', (e) => { if (dragging) fromPointer(e); });
  ['pointerup', 'pointercancel'].forEach((ev) => stage.addEventListener(ev, () => { dragging = false; }));

  // Intro: the heat map "washes in" from the edge to the middle.
  if (!prefersReduced) {
    const state = { v: 100 };
    set(100);
    gsap.to(state, {
      v: 50, duration: 1.6, delay: 0.5, ease: 'power3.inOut',
      onUpdate: () => { range.value = String(Math.round(state.v)); set(state.v); },
    });
  }
}

// ---- gauge: the final offset is server-rendered (works without JS); we animate to it
const ring = document.querySelector('[data-gauge-value]');
if (ring && !prefersReduced) {
  const target = parseFloat(ring.getAttribute('stroke-dashoffset')) || 0;
  gsap.fromTo(ring, { strokeDashoffset: 100 }, { strokeDashoffset: target, duration: 1.9, delay: 0.35, ease: 'power3.out' });
}
