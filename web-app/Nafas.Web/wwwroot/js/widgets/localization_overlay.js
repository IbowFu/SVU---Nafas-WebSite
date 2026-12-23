/** ES module. Mount once on a loaded or pending plain img; call destroy before removal. */
export function mountLocalization(image, { detections = [], gradCamUrl = '', lang = 'ar' } = {}) {
  if (!(image instanceof HTMLImageElement) || !image.parentNode) throw new TypeError('Expected mounted img');
  const ar = lang === 'ar';
  const root = document.createElement('div');
  root.className = 'nafas-widget';
  root.dir = ar ? 'rtl' : 'ltr';
  const frame = document.createElement('div');
  const controls = document.createElement('div');
  frame.className = 'nafas-frame';
  controls.className = 'nafas-controls';
  image.before(root);
  root.append(controls, frame);
  const ns = 'http://www.w3.org/2000/svg';
  const svg = document.createElementNS(ns,'svg');
  svg.setAttribute('viewBox','0 0 1 1');
  svg.setAttribute('preserveAspectRatio','none');
  const heat = new Image();
  heat.alt = 'Grad-CAM';
  const tip = document.createElement('span');
  tip.className = 'nafas-tooltip';
  tip.setAttribute('role','tooltip');
  frame.append(image,svg,heat,tip);
  let mode = 'boxes';
  const modes = ['boxes','gradcam','original'];
  const buttons = (ar ? ['مواضع الإصابة','Grad-CAM','الصورة الأصلية'] : ['Localization','Grad-CAM','Original']).map((text,i) => {
    const b = document.createElement('button');
    b.type = 'button';
    b.textContent = text;
    b.onclick = () => setMode(modes[i]);
    controls.append(b);
    return b;
  });
  function setMode(next) {
    if (!modes.includes(next) || (next === 'gradcam' && buttons[1].disabled)) return;
    mode = next;
    tip.hidden = true;
    svg.style.display = next === 'boxes' ? 'block' : 'none';
    heat.style.display = next === 'gradcam' ? 'block' : 'none';
    buttons.forEach((b,i) => b.setAttribute('aria-pressed',String(next === modes[i])));
  }
  function layout() {
    const w = image.clientWidth, h = image.clientHeight;
    const iw = image.naturalWidth, ih = image.naturalHeight;
    if (!iw || !ih || !w || !h) return;
    const fit = getComputedStyle(image).objectFit;
    const ratio = fit === 'cover' ? Math.max(w/iw,h/ih) : fit === 'none' ? 1 : Math.min(w/iw,h/ih,fit === 'scale-down' ? 1 : Infinity);
    const width = fit === 'fill' ? w : iw*ratio, height = fit === 'fill' ? h : ih*ratio;
    for (const el of [svg,heat]) Object.assign(el.style, { width:width+'px', height:height+'px', left:(w-width)/2+'px', top:(h-height)/2+'px' });
    tip.hidden = true;
  }
  function update(boxes, url = gradCamUrl) {
    gradCamUrl = url;
    svg.replaceChildren();
    for (const box of boxes) {
      const {x,y,width,height,confidence,region_ar,region_en} = box;
      if (![x,y,width,height,confidence].every(Number.isFinite) || x<0 || y<0 || width<=0 || height<=0 || x+width>1.000001 || y+height>1.000001 || confidence<0 || confidence>1) continue;
      const rect = document.createElementNS(ns,'rect');
      const label = `${region_ar} | ${region_en} · ${Math.round(confidence*100)}%`;
      for (const [key,val] of Object.entries({x,y,width,height,tabindex:0,'aria-label':label,'vector-effect':'non-scaling-stroke'})) rect.setAttribute(key,String(val));
      function show() {
        const r = rect.getBoundingClientRect(), f = frame.getBoundingClientRect();
        tip.textContent = label;
        tip.hidden = false;
        tip.style.left = Math.max(0,Math.min(r.left-f.left,f.width-tip.offsetWidth))+'px';
        tip.style.top = Math.max(0, r.top-f.top-tip.offsetHeight)+'px';
      }
      rect.onfocus = rect.onpointerenter = rect.onclick = show;
      rect.onblur = rect.onpointerleave = () => { tip.hidden = true; };
      svg.append(rect);
    }
    buttons[1].disabled = true;
    heat.onload = () => { buttons[1].disabled = false; };
    heat.onerror = () => { buttons[1].disabled = true; setMode('original'); };
    if (url) heat.src = url;
    else heat.removeAttribute('src');
    setMode(mode === 'gradcam' ? 'boxes' : mode);
    layout();
  }
  const observer = new ResizeObserver(layout);
  observer.observe(image);
  image.addEventListener('load',layout);
  update(detections);
  return { update, setMode, destroy() {
    observer.disconnect();
    image.removeEventListener('load',layout);
    if (root.contains(image)) root.replaceWith(image);
  }};
}
