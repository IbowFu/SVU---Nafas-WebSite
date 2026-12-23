import { gsap } from '../core/vendor.js';
import { prefersReduced } from '../core/motion.js';
import { t, fmtDateTime, fmtNumber } from '../core/i18n.js';
import { renderDonut, renderBars } from '../core/charts.js';

const root = document.querySelector('[data-history]');
if (root) init(root);

function init(root) {
  const endpoint = root.dataset.endpoint;
  const list = root.querySelector('[data-list]');
  const empty = root.querySelector('[data-empty]');
  const more = root.querySelector('[data-more]');
  const qInput = root.querySelector('[data-filter-q]');
  const fromInput = root.querySelector('[data-filter-from]');
  const toInput = root.querySelector('[data-filter-to]');
  const verdictGroup = root.querySelector('[data-filter-verdict]');
  const filters = root.querySelector('[data-filters]');

  let page = 1;
  let loading = false;
  let ticket = 0;

  const skeleton = () => {
    list.replaceChildren(...Array.from({ length: 6 }, () => {
      const card = document.createElement('div');
      card.className = 'skeleton-card';
      card.setAttribute('aria-hidden', 'true');
      card.innerHTML = '<div class="skeleton skeleton-thumb"></div><div class="skeleton skeleton-line"></div><div class="skeleton skeleton-line short"></div>';
      return card;
    }));
  };

  const query = (p) => {
    const u = new URLSearchParams({ handler: 'Data', page: String(p) });
    const q = qInput.value.trim();
    const v = verdictGroup.querySelector('input:checked')?.value;
    if (q) u.set('q', q);
    if (v) u.set('verdict', v);
    if (fromInput.value) u.set('from', fromInput.value);
    if (toInput.value) u.set('to', toInput.value);
    return u;
  };

  function card(item) {
    const a = document.createElement('a');
    a.className = 'h-card glass';
    a.href = `/Result/${item.id}`;

    const thumb = document.createElement('div');
    thumb.className = 'h-thumb';
    const img = document.createElement('img');
    img.src = item.originalUrl;
    img.alt = '';
    img.loading = 'lazy';
    img.decoding = 'async';
    thumb.appendChild(img);

    const body = document.createElement('div');
    body.className = 'h-body';

    const badges = document.createElement('div');
    const verdict = document.createElement('span');
    const isPn = item.verdict === 'pneumonia';
    verdict.className = `badge ${isPn ? 'badge-coral' : 'badge-teal'}`;
    verdict.textContent = t(isPn ? 'verdict_pneumonia' : 'verdict_normal');
    badges.appendChild(verdict);
    if (item.borderline) {
      const b = document.createElement('span');
      b.className = 'badge badge-amber';
      b.textContent = t('borderline');
      b.style.marginInlineStart = '0.4rem';
      badges.appendChild(b);
    }

    const code = document.createElement('span');
    code.className = 'h-code mono';
    code.textContent = item.code;

    const date = document.createElement('span');
    date.className = 'h-date';
    date.textContent = fmtDateTime(item.createdAtUtc);

    const meter = document.createElement('div');
    meter.className = `h-meter${isPn ? ' is-pneumonia' : ''}`;
    meter.title = `${fmtNumber(item.probability * 100, 1)}%`;
    const fill = document.createElement('i');
    fill.style.transform = `scaleX(${Math.max(0.02, item.probability)})`;
    meter.appendChild(fill);

    body.append(badges, code, date, meter);
    a.append(thumb, body);
    return a;
  }

  function showError() {
    const box = document.createElement('div');
    box.className = 'notice glass';
    const p = document.createElement('p');
    p.textContent = t('load_error');
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'btn btn-ghost btn-sm';
    btn.textContent = t('retry');
    btn.addEventListener('click', () => load(true));
    box.append(p, btn);
    list.replaceChildren(box);
  }

  async function load(reset) {
    if (loading && !reset) return;
    const mine = ++ticket;
    loading = true;
    list.setAttribute('aria-busy', 'true');
    if (reset) { page = 1; skeleton(); empty.hidden = true; more.hidden = true; }

    try {
      const res = await fetch(`${endpoint}?${query(page)}`, { headers: { Accept: 'application/json' }, credentials: 'same-origin' });
      if (mine !== ticket) return;
      if (res.redirected || res.status === 401) { location.reload(); return; }
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const data = await res.json();
      if (mine !== ticket) return;

      if (reset) list.replaceChildren();
      const cards = data.items.map(card);
      list.append(...cards);
      if (!prefersReduced) gsap.from(cards, { opacity: 0, y: 18, duration: 0.6, ease: 'power3.out', stagger: 0.05 });

      empty.hidden = data.total !== 0;
      more.hidden = !data.hasMore;
    } catch (err) {
      if (mine === ticket) { console.error('[nafas] history', err); showError(); }
    } finally {
      if (mine === ticket) { loading = false; list.setAttribute('aria-busy', 'false'); }
    }
  }

  async function loadStats() {
    const donut = root.querySelector('[data-chart-donut] .chart-body');
    const bars = root.querySelector('[data-chart-bars] .chart-body');
    try {
      const res = await fetch(`${endpoint}?handler=Stats`, { headers: { Accept: 'application/json' }, credentials: 'same-origin' });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const s = await res.json();
      renderDonut(donut, { pneumonia: s.pneumonia, normal: s.normal });
      renderBars(bars, s.daily);
      const set = (k, v) => { const el = root.querySelector(`[data-kpi="${k}"]`); if (el) el.textContent = v; };
      set('total', fmtNumber(s.total));
      set('pneumonia', fmtNumber(s.pneumonia));
      set('avg', s.total ? `${fmtNumber(s.averageConfidence * 100, 1)}%` : '–');
    } catch (err) {
      console.error('[nafas] stats', err);
      donut.textContent = bars.textContent = t('chart_none');
    }
  }

  let debounce;
  qInput.addEventListener('input', () => { clearTimeout(debounce); debounce = setTimeout(() => load(true), 300); });
  [fromInput, toInput].forEach((el) => el.addEventListener('change', () => load(true)));
  verdictGroup.addEventListener('change', () => load(true));
  filters.addEventListener('submit', (e) => e.preventDefault());
  more.addEventListener('click', () => { page += 1; load(false); });

  load(true);
  loadStats();
}
