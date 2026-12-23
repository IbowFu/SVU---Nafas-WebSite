import { prefersReduced } from './motion.js';

/** Custom cursor on desktop (fine pointer + hover) only. Native cursor stays on touch and in reduced-motion. */
export function initCursor() {
  if (prefersReduced || !matchMedia('(hover: hover) and (pointer: fine)').matches) return;

  const dot = Object.assign(document.createElement('div'), { className: 'cursor-dot' });
  const ring = Object.assign(document.createElement('div'), { className: 'cursor-ring' });
  dot.setAttribute('aria-hidden', 'true');
  ring.setAttribute('aria-hidden', 'true');
  document.body.append(dot, ring);

  let x = innerWidth / 2, y = innerHeight / 2, rx = x, ry = y, active = false;
  const interactive = 'a, button, label, summary, select, [role="button"], input[type="range"], [data-magnetic]';

  addEventListener('pointermove', (e) => {
    x = e.clientX; y = e.clientY;
    if (!active) { active = true; rx = x; ry = y; document.documentElement.classList.add('has-cursor'); }
    ring.classList.toggle('is-hover', !!e.target.closest?.(interactive));
  }, { passive: true });
  addEventListener('pointerdown', () => ring.classList.add('is-down'));
  addEventListener('pointerup', () => ring.classList.remove('is-down'));
  document.addEventListener('pointerleave', () => document.documentElement.classList.remove('has-cursor'));
  document.addEventListener('pointerenter', () => active && document.documentElement.classList.add('has-cursor'));

  (function loop() {
    rx += (x - rx) * 0.18; ry += (y - ry) * 0.18;
    dot.style.transform = `translate3d(${x}px, ${y}px, 0)`;
    ring.style.transform = `translate3d(${rx}px, ${ry}px, 0)`;
    requestAnimationFrame(loop);
  })();
}
