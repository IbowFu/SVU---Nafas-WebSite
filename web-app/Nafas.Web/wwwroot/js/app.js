import { gsap, ScrollTrigger, Lenis } from './core/vendor.js';
import { initTheme } from './core/theme.js';
import { initCursor } from './core/cursor.js';
import { initMagnetic } from './core/magnetic.js';
import { initReveals, initCountUps, prefersReduced } from './core/motion.js';
import { fmtDateTime } from './core/i18n.js';

const root = document.documentElement;

// Safety net: if anything below throws, never leave content hidden.
const failsafe = setTimeout(() => root.classList.add('reveal-failsafe'), 4000);

function initHeader() {
  const header = document.querySelector('[data-header]');
  const toggle = document.querySelector('[data-menu-toggle]');
  if (!header || !toggle) return;
  const set = (open) => {
    header.dataset.open = String(open);
    toggle.setAttribute('aria-expanded', String(open));
    window.__lenis?.[open ? 'stop' : 'start']();
  };
  toggle.addEventListener('click', () => set(header.dataset.open !== 'true'));
  addEventListener('keydown', (e) => { if (e.key === 'Escape' && header.dataset.open === 'true') { set(false); toggle.focus(); } });
  header.querySelectorAll('.nav a, .header-tools a').forEach((a) => a.addEventListener('click', () => set(false)));
}

function initSmoothScroll() {
  if (prefersReduced) return;
  const lenis = new Lenis({ lerp: 0.09, smoothWheel: true });
  window.__lenis = lenis;
  lenis.on('scroll', ScrollTrigger.update);
  gsap.ticker.add((time) => lenis.raf(time * 1000));
  gsap.ticker.lagSmoothing(0);

  document.querySelectorAll('.table-wrap, .header-panel').forEach((el) => el.setAttribute('data-lenis-prevent', ''));

  document.addEventListener('click', (e) => {
    const a = e.target.closest?.('a[href^="#"]');
    if (!a || a.hash.length < 2) return;
    const target = document.querySelector(a.hash);
    if (!target) return;
    e.preventDefault();
    lenis.scrollTo(target, { offset: -72, duration: 1.4 });
    history.pushState(null, '', a.hash);
    target.setAttribute('tabindex', '-1');
    target.focus({ preventScroll: true });
  });
}

function initMisc() {
  // Show UTC timestamps in the viewer's local time (Western digits).
  document.querySelectorAll('[data-local-time]').forEach((el) => {
    const iso = el.getAttribute('datetime');
    if (iso) el.textContent = fmtDateTime(iso);
  });
  // Native confirm for destructive forms.
  document.querySelectorAll('form[data-confirm]').forEach((form) => {
    form.addEventListener('submit', (e) => { if (!confirm(form.dataset.confirm)) e.preventDefault(); });
  });
  // Role selects submit on change (a <noscript> button covers no-JS).
  document.querySelectorAll('select[data-autosubmit]').forEach((sel) => sel.addEventListener('change', () => sel.form.submit()));
}

try {
  initTheme();
  initHeader();
  initMisc();
  initSmoothScroll();
  initCursor();
  initMagnetic();
  initReveals();
  initCountUps();
  clearTimeout(failsafe);
} catch (err) {
  console.error('[nafas] init failed, showing content without motion', err);
  root.classList.add('reveal-failsafe');
}
