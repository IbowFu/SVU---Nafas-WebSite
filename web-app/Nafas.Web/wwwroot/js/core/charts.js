import { gsap } from './vendor.js';
import { prefersReduced } from './motion.js';
import { t, isRtl, fmtDay, fmtNumber } from './i18n.js';

const NS = 'http://www.w3.org/2000/svg';
const svg = (name, attrs = {}) => {
  const el = document.createElementNS(NS, name);
  for (const [k, v] of Object.entries(attrs)) el.setAttribute(k, v);
  return el;
};

/** Donut of pneumonia vs normal. Pure SVG; colours come from CSS variables. */
export function renderDonut(container, { pneumonia, normal }) {
  const total = pneumonia + normal;
  container.replaceChildren();
  if (total === 0) {
    const p = document.createElement('p');
    p.className = 'caption';
    p.textContent = t('chart_none');
    container.appendChild(p);
    return;
  }
  const pPct = (pneumonia / total) * 100;
  const wrap = document.createElement('div');
  wrap.className = 'donut-wrap';

  const root = svg('svg', { viewBox: '0 0 120 120', class: 'donut', role: 'img',
    'aria-label': `${t('legend_pneumonia')}: ${pneumonia}, ${t('legend_normal')}: ${normal}` });
  root.appendChild(svg('circle', { class: 'd-track', cx: 60, cy: 60, r: 46, pathLength: 100 }));
  const nSeg = svg('circle', { class: 'd-normal', cx: 60, cy: 60, r: 46, pathLength: 100, 'stroke-dasharray': `${100 - pPct} ${pPct}`, 'stroke-dashoffset': 0 });
  const pSeg = svg('circle', { class: 'd-pneumonia', cx: 60, cy: 60, r: 46, pathLength: 100, 'stroke-dasharray': `${pPct} ${100 - pPct}`, 'stroke-dashoffset': -(100 - pPct) });
  root.append(nSeg, pSeg);
  const label = svg('text', { x: 60, y: 60 });
  label.textContent = fmtNumber(total);
  root.appendChild(label);

  const legend = document.createElement('ul');
  legend.className = 'legend';
  for (const [cls, key, n] of [['l-pneumonia', 'legend_pneumonia', pneumonia], ['l-normal', 'legend_normal', normal]]) {
    const li = document.createElement('li');
    const dot = document.createElement('i');
    dot.className = cls;
    const txt = document.createElement('span');
    txt.append(`${t(key)} `);
    const num = document.createElement('span');
    num.className = 'mono';
    num.textContent = fmtNumber(n);
    txt.appendChild(num);
    li.append(dot, txt);
    legend.appendChild(li);
  }
  wrap.append(root, legend);
  container.appendChild(wrap);

  if (!prefersReduced) {
    gsap.from([nSeg, pSeg], { opacity: 0, duration: 0.9, ease: 'power2.out', stagger: 0.12 });
    gsap.from(root, { rotate: -50, transformOrigin: '50% 50%', duration: 1.1, ease: 'power3.out' });
  }
}

/** 30-day bar chart. In RTL the timeline runs right-to-left, as an Arabic reader expects. */
export function renderBars(container, daily) {
  container.replaceChildren();
  const total = daily.reduce((s, d) => s + d.count, 0);
  const W = 600, H = 150, padB = 22, padT = 14;
  const n = daily.length;
  const gap = 6;
  const bw = (W - gap * (n - 1)) / n;
  const max = Math.max(1, ...daily.map((d) => d.count));

  const root = svg('svg', { viewBox: `0 0 ${W} ${H}`, class: 'bars', role: 'img', 'aria-label': t('chart_30d_summary', { total, days: n }) });
  root.appendChild(svg('line', { class: 'axis', x1: 0, x2: W, y1: H - padB, y2: H - padB }));

  const rects = [];
  daily.forEach((d, i) => {
    const h = d.count === 0 ? 3 : Math.max(6, ((H - padB - padT) * d.count) / max);
    const slot = isRtl ? n - 1 - i : i;
    const rect = svg('rect', { x: slot * (bw + gap), y: H - padB - h, width: bw, height: h, rx: 3, class: d.count === 0 ? 'zero' : '' });
    const title = svg('title');
    title.textContent = t('bar_tip', { date: fmtDay(d.date), count: d.count });
    rect.appendChild(title);
    root.appendChild(rect);
    rects.push(rect);
  });

  const startLabel = svg('text', { x: isRtl ? W : 0, y: H - 6, 'text-anchor': 'start' });
  startLabel.setAttribute('text-anchor', isRtl ? 'end' : 'start');
  startLabel.textContent = fmtDay(daily[0].date);
  const endLabel = svg('text', { x: isRtl ? 0 : W, y: H - 6 });
  endLabel.setAttribute('text-anchor', isRtl ? 'start' : 'end');
  endLabel.textContent = fmtDay(daily[n - 1].date);
  root.append(startLabel, endLabel);
  container.appendChild(root);

  if (!prefersReduced) {
    gsap.from(rects, { attr: { height: 0, y: H - padB }, duration: 0.9, ease: 'power3.out', stagger: 0.018 });
  }
}
