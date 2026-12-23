// Lesion-localization viewer on /Result/{id}: 3 modes (boxes / Grad-CAM / original) from the upgrade-pack widget.
// The existing before/after slider (result.js) is untouched. Data comes from data-* attributes (no inline scripts: CSP).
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
    // Boxes are the default view only when there are boxes; otherwise start from the plain image.
    if (detections.length === 0) widget.setMode('original');
  } catch (err) {
    // Never break the result page: fall back to the plain image that is already in the markup.
    console.error('[nafas] localization viewer failed', err);
  }
}
