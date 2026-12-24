import { prefersReduced } from '../core/motion.js';
import { isRtl } from '../core/i18n.js';

const hero = document.querySelector('[data-hero]');
const canvas = hero?.querySelector('[data-hero-canvas]');


async function mountHero() {
  if (!hero || !canvas) return;
  const saveData = navigator.connection?.saveData === true;
  if (saveData) { hero.classList.add('no-webgl'); return; }
  try {
    const { mountLungs } = await import('../hero-lungs.min.js');
    const handle = mountLungs(canvas, { reducedMotion: prefersReduced, rtl: isRtl });
    if (!handle) throw new Error('WebGL unavailable');
    hero.classList.add('is-live');
    addEventListener('pagehide', () => handle.destroy(), { once: true });
  } catch (err) {
    console.warn('[nafas] hero fallback:', err);
    hero.classList.add('no-webgl');
  }
}

if ('requestIdleCallback' in window) requestIdleCallback(mountHero, { timeout: 1500 });
else setTimeout(mountHero, 250);
