// Strings for scripts come from the server (resx keys "js_*") as JSON, so there is one source of truth per language.
let dict = {};
try {
  dict = JSON.parse(document.getElementById('i18n')?.textContent || '{}');
} catch {
  dict = {};
}

export const lang = document.documentElement.lang || 'ar';
export const isRtl = document.documentElement.dir === 'rtl';

export function t(key, vars) {
  let s = dict[key] ?? key;
  if (vars) for (const [k, v] of Object.entries(vars)) s = s.replaceAll(`{${k}}`, String(v));
  return s;
}

// "-u-nu-latn" keeps Western digits (0-9) in Arabic too, matching the rest of the UI.
const locale = `${lang}-u-nu-latn`;
// yyyy-MM-dd HH:mm in the viewer's local time: unambiguous, Western digits, and immune to bidi reordering.
export const fmtDateTime = (iso) => {
  const d = new Date(iso);
  const p = (n) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
};
export const fmtDay = (iso) => new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short' }).format(new Date(iso));
export const fmtNumber = (n, digits = 0) =>
  new Intl.NumberFormat('en-US', { minimumFractionDigits: digits, maximumFractionDigits: digits }).format(n);
