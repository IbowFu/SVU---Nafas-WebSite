import { gsap } from '../core/vendor.js';
import { prefersReduced } from '../core/motion.js';
import { t, fmtNumber } from '../core/i18n.js';

const form = document.querySelector('[data-analyze-form]');
if (form) init(form);

function init(form) {
  const maxMb = Number(form.dataset.maxMb) || 10;
  const q = (s) => form.querySelector(s);
  const frame = q('[data-dropzone]');
  const input = q('[data-file-input]');
  const dropLabel = q('[data-drop-label]');
  const preview = q('[data-preview]');
  const previewImg = q('[data-preview-img]');
  const statusBox = q('[data-status]');
  const statusText = q('[data-status-text]');
  const progress = q('[data-progress]');
  const bar = q('[data-progress-bar]');
  const confirmBox = q('[data-confirm]');
  const submit = q('[data-submit]');
  const reset = q('[data-reset]');
  const errorBox = q('[data-error]');

  let file = null;
  let busy = false;
  let objectUrl = null;
  let phaseTimers = [];
  let barTween = null;

  const setError = (msg) => { errorBox.textContent = msg; errorBox.hidden = !msg; };
  const setStatus = (msg) => { statusText.textContent = msg; };
  const update = () => { submit.disabled = busy || !file || !confirmBox.checked; };
  // FSI..PDI isolate Latin text so it cannot reorder the surrounding Arabic sentence.
  const isolate = (text) => `\u2068${text}\u2069`;
  const sizeText = (b) => (b < 1024 * 1024 ? `${fmtNumber(b / 1024)} KB` : `${fmtNumber(b / 1024 / 1024, 1)} MB`);

  function setProgress(v, duration = 0.4) {
    barTween?.kill();
    barTween = gsap.to(bar, { scaleX: v, duration: prefersReduced ? 0 : duration, ease: 'power2.out' });
  }

  function validate(f) {
    const okType = /^image\/(jpeg|png)$/.test(f.type) || /\.(jpe?g|png)$/i.test(f.name);
    if (!okType) return t('err_type');
    if (f.size === 0) return t('err_empty');
    if (f.size > maxMb * 1024 * 1024) return t('err_size', { max: maxMb });
    return null;
  }

  function choose(f) {
    setError('');
    const err = validate(f);
    if (err) { setError(err); return; }
    file = f;
    if (objectUrl) URL.revokeObjectURL(objectUrl);
    objectUrl = URL.createObjectURL(f);
    previewImg.src = objectUrl;
    dropLabel.hidden = true;
    preview.hidden = false;
    reset.hidden = false;
    statusBox.hidden = false;
    setStatus(t('file_ready', { name: isolate(f.name), size: isolate(sizeText(f.size)) }));
    update();
  }

  function clearFile() {
    file = null;
    input.value = '';
    if (objectUrl) URL.revokeObjectURL(objectUrl);
    objectUrl = null;
    previewImg.removeAttribute('src');
    preview.hidden = true;
    dropLabel.hidden = false;
    reset.hidden = true;
    statusBox.hidden = true;
    progress.hidden = true;
    frame.classList.remove('is-scanning');
    setError('');
    update();
  }

  // ---- picking / dropping
  input.addEventListener('change', () => { if (input.files?.[0]) choose(input.files[0]); });
  ['dragenter', 'dragover'].forEach((ev) => frame.addEventListener(ev, (e) => { e.preventDefault(); if (!busy) frame.classList.add('is-over'); }));
  ['dragleave', 'dragend'].forEach((ev) => frame.addEventListener(ev, () => frame.classList.remove('is-over')));
  frame.addEventListener('drop', (e) => {
    e.preventDefault();
    frame.classList.remove('is-over');
    if (busy) return;
    const f = e.dataTransfer?.files?.[0];
    if (!f) return;
    try { const dt = new DataTransfer(); dt.items.add(f); input.files = dt.files; } catch { /* older browsers: we append the file manually on submit */ }
    choose(f);
  });
  reset.addEventListener('click', () => { if (!busy) clearFile(); });
  confirmBox.addEventListener('change', update);

  // ---- submit
  form.addEventListener('submit', (e) => {
    e.preventDefault();
    if (busy || !file) return;
    if (!confirmBox.checked) { setError(t('err_confirm')); return; }
    send();
  });

  function startPhases() {
    const steps = [['status_preparing', 0], ['status_analyzing', 1400], ['status_heatmap', 6500]];
    steps.forEach(([key, at]) => phaseTimers.push(setTimeout(() => setStatus(t(key)), at)));
    setProgress(0.92, 16); // eases toward 92% while the server works; real completion jumps to 100%
  }
  const stopPhases = () => { phaseTimers.forEach(clearTimeout); phaseTimers = []; };

  function send() {
    busy = true;
    update();
    setError('');
    reset.disabled = true;
    frame.classList.add('is-scanning');
    statusBox.hidden = false;
    progress.hidden = false;
    gsap.set(bar, { scaleX: 0 });
    setStatus(t('status_uploading'));

    const data = new FormData(form);          // includes the antiforgery token
    data.set('file', file, file.name);        // explicit: works even if input.files could not be set
    data.set('confirm', 'true');

    const xhr = new XMLHttpRequest();
    xhr.open('POST', form.getAttribute('action') || location.pathname);
    xhr.setRequestHeader('X-Requested-With', 'fetch');
    xhr.responseType = 'json';
    xhr.timeout = 120000;

    xhr.upload.onprogress = (e) => { if (e.lengthComputable) setProgress((e.loaded / e.total) * 0.3, 0.2); };
    xhr.upload.onload = startPhases;

    xhr.onload = () => {
      stopPhases();
      const body = xhr.response;
      if (xhr.status >= 200 && xhr.status < 300 && body?.ok && body.redirect) return succeed(body.redirect);
      if (xhr.status >= 200 && xhr.status < 300 && !body) return fail(t('err_auth'));   // redirected to the login page
      fail(body?.message || statusMessage(xhr.status));
    };
    xhr.onerror = () => { stopPhases(); fail(t('err_network')); };
    xhr.ontimeout = () => { stopPhases(); fail(t('err_timeout')); };
    xhr.send(data);
  }

  function statusMessage(status) {
    if (status === 413) return t('err_size', { max: maxMb });
    if (status === 429) return t('err_429');
    if (status === 401 || status === 403) return t('err_auth');
    return t('err_generic');
  }

  function succeed(url) {
    setStatus(t('status_done'));
    setProgress(1, 0.3);
    setTimeout(() => location.assign(url), prefersReduced ? 0 : 650);
  }

  function fail(message) {
    busy = false;
    frame.classList.remove('is-scanning');
    progress.hidden = true;
    reset.disabled = false;
    statusBox.hidden = true;
    setError(message);
    update();
  }
}
