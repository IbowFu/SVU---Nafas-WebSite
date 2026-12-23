/**
 * Hero: ~16k particles shaped like two lungs and a bronchial tree that slowly "breathe" and
 * react subtly to the cursor. Only this file imports three.js (tree-shaken, minified), and it is
 * loaded lazily, on the landing page only.
 */
import {
  AdditiveBlending, BufferAttribute, BufferGeometry, NormalBlending, PerspectiveCamera,
  Points, Scene, ShaderMaterial, Vector2, Vector3, WebGLRenderer, Color,
} from 'three';

const BREATH_SECONDS = 7.2;

const VERT = /* glsl */ `
attribute float aSeed;
attribute float aType;   // 0 = lung volume, 1 = airway
attribute float aLung;   // -1 left, +1 right, 0 trachea
uniform float uTime;
uniform float uBreath;
uniform float uSize;
uniform float uPR;
uniform float uOffsetX;
uniform float uOffsetY;
uniform float uRef;
uniform vec3  uMouse;
uniform float uMouseOn;
varying float vAlpha;
varying float vGlow;
varying float vType;
varying float vBreath;

void main() {
  vec3 p = position;
  float lung = step(0.5, abs(aLung));

  // Breathing: each lung swells outward from its own centre and the base drops a little.
  vec3 centre = vec3(aLung * 0.58, -0.05, 0.0);
  p = centre + (p - centre) * (1.0 + 0.085 * uBreath * lung);
  p.y -= 0.05 * uBreath * lung * smoothstep(0.4, -0.8, position.y);
  p.y += 0.02 * uBreath * (1.0 - lung);

  // Slow organic drift.
  p += 0.011 * vec3(
    sin(uTime * 0.60 + aSeed * 40.0),
    cos(uTime * 0.50 + aSeed * 31.0),
    sin(uTime * 0.40 + aSeed * 17.0));

  p.x += uOffsetX;
  p.y += uOffsetY;

  // Cursor: nearby particles are nudged away and glow.
  float d = distance(p.xy, uMouse.xy);
  float near = smoothstep(0.62, 0.0, d) * uMouseOn;
  vec2 away = normalize(p.xy - uMouse.xy + vec2(1e-4));
  p.xy += away * near * 0.10;
  p.z  += near * 0.22;

  vec4 mv = modelViewMatrix * vec4(p, 1.0);
  gl_Position = projectionMatrix * mv;

  float size = uSize * (0.55 + aSeed * 0.95) * (1.0 + 0.55 * aType) * (1.0 + near * 0.8);
  gl_PointSize = size * uPR * (uRef / -mv.z);

  vAlpha  = 0.42 + 0.58 * aSeed;
  vGlow   = near;
  vType   = aType;
  vBreath = uBreath;
}`;

const FRAG = /* glsl */ `
precision mediump float;
uniform vec3 uColorA;
uniform vec3 uColorB;
uniform vec3 uColorC;
uniform float uAlphaBoost;
varying float vAlpha;
varying float vGlow;
varying float vType;
varying float vBreath;

void main() {
  vec2 c = gl_PointCoord - 0.5;
  float d = length(c);
  if (d > 0.5) discard;
  float a = pow(smoothstep(0.5, 0.0, d), 1.7);
  vec3 col = mix(uColorA, uColorB, clamp(vType * 0.75 + vGlow * 0.7, 0.0, 1.0));
  col = mix(col, uColorC, vBreath * 0.22 * (1.0 - vType));   // a hint of warmth at full inhale
  gl_FragColor = vec4(col, a * vAlpha * uAlphaBoost);
}`;

// ---------------------------------------------------------------- geometry
function mulberry32(seed) {
  let a = seed >>> 0;
  return () => {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const smooth = (a, b, x) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };

function sampleLung(side, rng) {
  const u = rng() * 2 - 1, th = rng() * Math.PI * 2, s = Math.sqrt(1 - u * u);
  let nx = s * Math.cos(th), ny = u, nz = s * Math.sin(th);
  const shell = 1 - Math.pow(rng(), 2.6) * 0.55;            // biased toward the surface
  nx *= shell; ny *= shell; nz *= shell;

  const apex = smooth(-1, 0.9, ny);                           // 0 base -> 1 apex
  const widthF = 0.62 + 0.38 * (1 - apex);                    // broad base, narrow apex
  const x = nx * 0.5 * widthF;
  let y = ny * 0.98;
  if (y < -0.75) y = -0.75 + (y + 0.75) * 0.25;               // flattened diaphragm
  const z = nz * 0.4 * (0.7 + 0.3 * (1 - apex));
  return [side * (0.58 + x - 0.1 * apex), y - 0.05, z];
}

function buildAirways(rng, target) {
  const pts = [];
  const seg = (a, b, n, jitter) => {
    for (let i = 0; i < n; i++) {
      const t = rng();
      pts.push([
        a[0] + (b[0] - a[0]) * t + (rng() - 0.5) * jitter,
        a[1] + (b[1] - a[1]) * t + (rng() - 0.5) * jitter,
        a[2] + (b[2] - a[2]) * t + (rng() - 0.5) * jitter,
      ]);
    }
  };
  // trachea
  seg([0, 1.28, 0], [0, 0.62, 0], Math.round(target * 0.14), 0.05);

  const branch = (start, dir, len, depth, side) => {
    const end = [start[0] + dir[0] * len, start[1] + dir[1] * len, start[2] + dir[2] * len];
    seg(start, end, Math.round(target * 0.045 * (0.5 + depth * 0.22)), 0.022 + depth * 0.004);
    if (depth <= 0) return;
    for (let k = 0; k < 2; k++) {
      const ang = (k === 0 ? 1 : -1) * (0.38 + rng() * 0.42);
      const c = Math.cos(ang), sn = Math.sin(ang);
      let nd = [dir[0] * c - dir[1] * sn, dir[0] * sn + dir[1] * c, dir[2] + (rng() - 0.5) * 0.7];
      nd[0] += side * 0.12; nd[1] -= 0.12;
      const m = Math.hypot(nd[0], nd[1], nd[2]) || 1;
      branch(end, [nd[0] / m, nd[1] / m, nd[2] / m], len * 0.76, depth - 1, side);
    }
  };
  for (const side of [-1, 1]) {
    const first = [side * 0.34, -0.32, 0];
    const m = Math.hypot(first[0], first[1]);
    branch([0, 0.62, 0], [first[0] / m, first[1] / m, 0], 0.42, 4, side);
  }
  return pts;
}

function buildGeometry(count) {
  const rng = mulberry32(20260701);
  const position = new Float32Array(count * 3);
  const seed = new Float32Array(count);
  const type = new Float32Array(count);
  const lung = new Float32Array(count);

  const airwayTarget = Math.round(count * 0.2);
  const airways = buildAirways(rng, airwayTarget);
  let i = 0;
  const put = (p, t, l) => {
    position[i * 3] = p[0]; position[i * 3 + 1] = p[1]; position[i * 3 + 2] = p[2];
    seed[i] = rng(); type[i] = t; lung[i] = l; i++;
  };
  for (const p of airways) {
    if (i >= count) break;
    put(p, 1, Math.abs(p[0]) < 0.06 && p[1] > 0.6 ? 0 : (p[0] < 0 ? -1 : 1));
  }
  let side = 1;
  while (i < count) { put(sampleLung(side, rng), 0, side); side = -side; }

  const g = new BufferGeometry();
  g.setAttribute('position', new BufferAttribute(position, 3));
  g.setAttribute('aSeed', new BufferAttribute(seed, 1));
  g.setAttribute('aType', new BufferAttribute(type, 1));
  g.setAttribute('aLung', new BufferAttribute(lung, 1));
  return g;
}

// ------------------------------------------------------------------ mount
export function mountLungs(canvas, { reducedMotion = false, rtl = false } = {}) {
  let renderer;
  try {
    renderer = new WebGLRenderer({ canvas, alpha: true, antialias: false, powerPreference: 'high-performance' });
  } catch {
    return null;
  }

  const lowPower = (navigator.hardwareConcurrency || 8) <= 4 || (navigator.deviceMemory || 8) <= 4;
  const small = Math.min(innerWidth, innerHeight) < 700;
  const count = Math.round(16000 * (small ? 0.45 : 1) * (lowPower ? 0.65 : 1));

  const scene = new Scene();
  const camera = new PerspectiveCamera(38, 1, 0.1, 50);
  camera.position.set(0, 0.05, 4.4);

  const geometry = buildGeometry(count);
  const material = new ShaderMaterial({
    vertexShader: VERT,
    fragmentShader: FRAG,
    transparent: true,
    depthWrite: false,
    blending: AdditiveBlending,
    uniforms: {
      uTime: { value: 0 }, uBreath: { value: 0.35 }, uSize: { value: 1.9 },
      uPR: { value: 1 }, uOffsetX: { value: 0 }, uOffsetY: { value: 0 }, uRef: { value: 3.3 },
      uMouse: { value: new Vector3(9, 9, 0) }, uMouseOn: { value: 0 },
      uColorA: { value: new Color('#2DD4BF') }, uColorB: { value: new Color('#F2EDE4') },
      uColorC: { value: new Color('#F5B454') }, uAlphaBoost: { value: 1 },
    },
  });
  const points = new Points(geometry, material);
  points.frustumCulled = false;
  scene.add(points);

  // ---- theme: additive glow on dark, darker teal with normal blending on light
  const applyTheme = () => {
    const light = document.documentElement.dataset.theme === 'light';
    material.blending = light ? NormalBlending : AdditiveBlending;
    material.uniforms.uColorA.value.set(light ? '#0B7F73' : '#2DD4BF');
    material.uniforms.uColorB.value.set(light ? '#12303A' : '#F2EDE4');
    material.uniforms.uColorC.value.set(light ? '#B7791F' : '#F5B454');
    material.uniforms.uAlphaBoost.value = light ? 1.7 : 1;
    material.needsUpdate = true;
    if (!running) renderOnce();
  };
  const themeObserver = new MutationObserver(applyTheme);
  themeObserver.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });

  // ---- sizing
  const pr = Math.min(window.devicePixelRatio || 1, 1.75);
  const resize = () => {
    const w = canvas.clientWidth || 1, h = canvas.clientHeight || 1;
    renderer.setPixelRatio(pr);
    renderer.setSize(w, h, false);
    camera.aspect = w / h;
    camera.updateProjectionMatrix();
    material.uniforms.uPR.value = pr * (h / 800 + 0.35);
    // Wide screens: lungs sit on the inline-end side (opposite the headline). Narrow screens: centred,
    // with the camera pulled back so both lungs fit the width instead of being cropped.
    const aspect = w / h;
    const halfFov = Math.tan((camera.fov * Math.PI) / 360);
    if (aspect < 1.1) {
      const z = Math.min(11, 3.4 / (2 * halfFov * aspect));
      camera.position.z = z;
      material.uniforms.uOffsetX.value = 0;
      material.uniforms.uOffsetY.value = 2 * z * halfFov * 0.26;   // lungs sit in the empty upper part; text is at the bottom
      material.uniforms.uRef.value = z * 0.95;                    // keep particle size constant when the camera pulls back
    } else {
      camera.position.z = 4.6;
      material.uniforms.uOffsetY.value = 0;
      material.uniforms.uRef.value = 3.3;
      const visibleWidth = 2 * camera.position.z * halfFov * aspect;
      const offset = visibleWidth * 0.235;
      material.uniforms.uOffsetX.value = rtl ? -offset : offset;
    }
    camera.updateProjectionMatrix();
    if (!running) renderOnce();
  };
  const resizeObserver = new ResizeObserver(resize);
  resizeObserver.observe(canvas);

  // ---- cursor (smoothed; unprojected onto the z=0 plane)
  const target = new Vector2(0, 0), eased = new Vector2(0, 0);
  let mouseOn = 0, mouseOnTarget = 0;
  const ray = new Vector3(), world = new Vector3();
  const onMove = (e) => {
    const r = canvas.getBoundingClientRect();
    target.set(((e.clientX - r.left) / r.width) * 2 - 1, -(((e.clientY - r.top) / r.height) * 2 - 1));
    mouseOnTarget = e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom ? 1 : 0;
  };
  const onLeave = () => { mouseOnTarget = 0; };
  if (!reducedMotion) {
    addEventListener('pointermove', onMove, { passive: true });
    document.addEventListener('pointerleave', onLeave);
  }

  // ---- loop
  let running = false, visible = true, raf = 0, last = performance.now(), elapsed = 0;
  const renderOnce = () => renderer.render(scene, camera);

  const frame = (now) => {
    raf = requestAnimationFrame(frame);
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now; elapsed += dt;

    const phase = (elapsed % BREATH_SECONDS) / BREATH_SECONDS;
    material.uniforms.uBreath.value = 0.5 - 0.5 * Math.cos(phase * Math.PI * 2);
    material.uniforms.uTime.value = elapsed;

    eased.lerp(target, 1 - Math.exp(-dt * 4));
    mouseOn += (mouseOnTarget - mouseOn) * (1 - Math.exp(-dt * 5));
    material.uniforms.uMouseOn.value = mouseOn;

    // Gentle parallax: the camera orbits a few degrees.
    camera.position.x = eased.x * 0.28;
    camera.position.y = 0.05 + eased.y * 0.16;
    camera.lookAt(0, 0, 0);
    camera.updateMatrixWorld();

    ray.set(eased.x, eased.y, 0.5).unproject(camera).sub(camera.position).normalize();
    const t = -camera.position.z / ray.z;
    world.copy(camera.position).addScaledVector(ray, t);
    material.uniforms.uMouse.value.copy(world);

    renderer.render(scene, camera);
  };

  const start = () => { if (!running && !reducedMotion && visible && !document.hidden) { running = true; last = performance.now(); raf = requestAnimationFrame(frame); } };
  const stop = () => { running = false; cancelAnimationFrame(raf); };

  const io = new IntersectionObserver(([entry]) => { visible = entry.isIntersecting; visible ? start() : stop(); }, { threshold: 0.01 });
  io.observe(canvas);
  const onVis = () => (document.hidden ? stop() : start());
  document.addEventListener('visibilitychange', onVis);

  applyTheme();
  resize();
  renderOnce();
  start();

  return {
    destroy() {
      stop(); io.disconnect(); resizeObserver.disconnect(); themeObserver.disconnect();
      removeEventListener('pointermove', onMove); document.removeEventListener('pointerleave', onLeave);
      document.removeEventListener('visibilitychange', onVis);
      geometry.dispose(); material.dispose(); renderer.dispose();
    },
  };
}
