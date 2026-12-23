import { gsap, ScrollTrigger } from './vendor.js';

export const prefersReduced = matchMedia('(prefers-reduced-motion: reduce)').matches;

/**
 * Splits text into WORDS only, never letters: Arabic letters join, so splitting per character
 * would break the shaping. Each word sits in an overflow mask so it can slide up into view.
 */
export function splitWords(el) {
  if (el.dataset.split === '1') return el.querySelectorAll('.wi');
  const text = el.textContent.trim();
  el.setAttribute('aria-label', text);
  el.textContent = '';
  const frag = document.createDocumentFragment();
  text.split(/\s+/).forEach((word, i, arr) => {
    const mask = document.createElement('span');
    mask.className = 'w';
    mask.setAttribute('aria-hidden', 'true');
    const inner = document.createElement('span');
    inner.className = 'wi';
    inner.textContent = word;
    mask.appendChild(inner);
    frag.appendChild(mask);
    if (i < arr.length - 1) frag.appendChild(document.createTextNode(' '));
  });
  el.appendChild(frag);
  el.dataset.split = '1';
  el.classList.add('words-ready');
  return el.querySelectorAll('.wi');
}

function playWords(el, delay = 0) {
  const words = el.querySelectorAll('.wi');
  gsap.fromTo(
    words,
    { yPercent: 115 },
    {
      yPercent: 0, duration: 1.05, ease: 'power4.out', stagger: 0.07, delay,
      onComplete: () => { el.classList.add('words-done'); gsap.set(words, { clearProps: 'transform' }); },
    },
  );
}

/** Masked word reveals + staggered fades, driven by ScrollTrigger. Hero items (in the first viewport) play at once. */
export function initReveals() {
  if (prefersReduced) return;

  document.querySelectorAll('[data-reveal-words]').forEach((el) => {
    splitWords(el);
    const top = el.getBoundingClientRect().top;
    if (top < innerHeight * 0.85) playWords(el, 0.15);
    else ScrollTrigger.create({ trigger: el, start: 'top 88%', once: true, onEnter: () => playWords(el) });
  });

  const items = gsap.utils.toArray('[data-reveal]');
  const inView = items.filter((el) => el.getBoundingClientRect().top < innerHeight * 0.9);
  if (inView.length) gsap.to(inView, { opacity: 1, y: 0, duration: 0.95, ease: 'power3.out', stagger: 0.09, delay: 0.35 });

  const later = items.filter((el) => !inView.includes(el));
  if (later.length) ScrollTrigger.batch(later, {
    start: 'top 90%',
    once: true,
    onEnter: (batch) => gsap.to(batch, { opacity: 1, y: 0, duration: 0.9, ease: 'power3.out', stagger: 0.1, overwrite: true }),
  });
}

/** Animates numbers from 0 to data-count (keeps data-decimals). Western digits always. */
export function initCountUps(root = document) {
  root.querySelectorAll('[data-count]').forEach((el) => {
    const target = parseFloat(el.dataset.count);
    const decimals = parseInt(el.dataset.decimals || '0', 10);
    if (Number.isNaN(target)) return;
    const show = (v) => { el.textContent = v.toFixed(decimals); };
    if (prefersReduced) { show(target); return; }
    const state = { v: 0 };
    show(0);
    const run = () => gsap.to(state, { v: target, duration: 1.8, ease: 'power3.out', onUpdate: () => show(state.v), onComplete: () => show(target) });
    // Critical values (the result gauge) count up at once; decorative ones wait until scrolled into view.
    if (el.hasAttribute('data-count-now') || el.getBoundingClientRect().top < innerHeight) run();
    else ScrollTrigger.create({ trigger: el, start: 'top 92%', once: true, onEnter: run });
  });
}
