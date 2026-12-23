import { prefersReduced } from './motion.js';

/** Buttons drift slightly toward the pointer. Offsets are CSS variables, so RTL/LTR need no special case. */
export function initMagnetic() {
  if (prefersReduced || !matchMedia('(hover: hover) and (pointer: fine)').matches) return;
  document.querySelectorAll('[data-magnetic]').forEach((el) => {
    const strength = 0.28, max = 12;
    el.addEventListener('pointermove', (e) => {
      const r = el.getBoundingClientRect();
      const dx = e.clientX - (r.left + r.width / 2);
      const dy = e.clientY - (r.top + r.height / 2);
      el.style.setProperty('--mx', `${Math.max(-max, Math.min(max, dx * strength))}px`);
      el.style.setProperty('--my', `${Math.max(-max, Math.min(max, dy * strength))}px`);
    });
    el.addEventListener('pointerleave', () => { el.style.setProperty('--mx', '0px'); el.style.setProperty('--my', '0px'); });
  });
}
