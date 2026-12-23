import { renderBars } from '../core/charts.js';

const holder = document.querySelector('[data-chart-bars][data-series]');
if (holder) {
  try {
    const series = JSON.parse(holder.dataset.series || '[]');
    if (series.length) renderBars(holder.querySelector('.chart-body'), series);
  } catch (err) {
    console.error('[nafas] admin chart', err);
  }
}
