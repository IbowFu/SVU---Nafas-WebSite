

import { mountLocalization } from '../widgets/localization_overlay.js';

const host = document.querySelector('[data-localize]');
const image = host?.querySelector('img');

if (host && image) {
  let detections = [];
  try {
    const parsed = JSON.parse(host.dataset.detections || '[]');
    if (Array.isArray(parsed)) detections = parsed;
  } catch {
    detections = [];
  }

  try {
    const widget = mountLocalization(image, {
      detections,
      gradCamUrl: host.dataset.gradcamUrl || '',
      lang: host.dataset.lang === 'en' ? 'en' : 'ar',
    });
    if (detections.length === 0) widget.setMode('original');
  } catch (err) {
    console.error('[nafas] localization viewer failed', err);
  }
}
