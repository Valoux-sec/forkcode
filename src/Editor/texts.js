// Texts of the find bar. The page is written in Turkish; other languages are looked up here.
const TEXTS = {
  en: {
    'Değiştir (Ctrl+H)': 'Replace (Ctrl+H)', 'Bul': 'Find', 'Büyük/küçük harf (Alt+C)': 'Match case (Alt+C)', 'Tam kelime (Alt+W)': 'Whole word (Alt+W)',
    'Önceki (Shift+Enter)': 'Previous (Shift+Enter)', 'Sonraki (Enter)': 'Next (Enter)', 'Kapat (Esc)': 'Close (Esc)', 'Değiştir': 'Replace',
    'Değiştir (Ctrl+Shift+1)': 'Replace (Ctrl+Shift+1)', 'Tümünü değiştir (Ctrl+Alt+Enter)': 'Replace all (Ctrl+Alt+Enter)', 'Tümü': 'All',
    'Geçersiz regex': 'Invalid regex', 'Sonuç yok': 'No results',
  },
};
const LANG = new URLSearchParams(location.search).get('lang') || 'tr';
const T = s => LANG === 'tr' ? s : (TEXTS[LANG] || TEXTS.en)[s] || s;
document.documentElement.lang = LANG;
for (const el of document.querySelectorAll('#find button, #find input')) {
  if (el.title) el.title = T(el.title);
  if (el.placeholder) el.placeholder = T(el.placeholder);
  if (el.classList.contains('txt')) el.textContent = T(el.textContent);
}
