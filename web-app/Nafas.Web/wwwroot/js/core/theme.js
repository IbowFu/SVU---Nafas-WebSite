export function initTheme() {
  const root = document.documentElement;
  const meta = document.querySelector('meta[name="theme-color"]');
  document.querySelectorAll('[data-theme-toggle]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const next = root.dataset.theme === 'light' ? 'dark' : 'light';
      root.dataset.theme = next;
      try { localStorage.setItem('nafas-theme', next); } catch { /* storage blocked */ }
      if (meta) meta.setAttribute('content', next === 'light' ? '#F2EDE4' : '#070B14');
    });
  });
}
