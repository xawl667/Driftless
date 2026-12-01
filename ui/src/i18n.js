// Traduction de l'interface. Le français est la langue source :
//  - les textes de index.html sont traduits au chargement (chaque texte est cherché tel quel dans EN) ;
//  - les textes créés par le code passent par t('Texte français', { variables }).
// La langue vient du cœur (window.__lang, injecté avant les scripts) ; changer de langue recharge l'interface.
// Hors de l'app (navigateur) : ?lang=en pour tester.
import { EN } from './i18n-en.js';

const requested = window.__lang ?? new URLSearchParams(location.search).get('lang') ?? 'fr';
export const lang = requested === 'en' ? 'en' : 'fr';
const en = lang === 'en';
document.documentElement.lang = lang;

/** Textes sans traduction (vérifiés pendant le développement : window.__missing). */
const missing = new Set();
window.__missing = missing;

export function t(fr, vars) {
  let s = fr;
  if (en) {
    s = EN[fr];
    if (s == null) { if (hasWords(fr)) missing.add(fr); s = fr; }
  }
  if (vars) s = s.replace(/\{(\w+)\}/g, (_, k) => vars[k] ?? '');
  return s;
}

/** Nombre décimal dans le format de la langue (« 0,25 » ou « 0.25 »). */
export const num = (v, digits = 2) =>
  Number(v).toLocaleString(en ? 'en-US' : 'fr-FR', { maximumFractionDigits: digits });

/** Pourcentage : « 40 % » en français, « 40% » en anglais. */
export const pct = v => en ? `${v}%` : `${v} %`;

const ATTRS = ['title', 'placeholder', 'aria-label', 'label'];
const hasWords = s => /\p{L}{2,}/u.test(s);

/** Traduit les textes fixes d'un morceau de page (index.html au chargement). */
export function translateDom(root) {
  if (!en) return;
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const parent = node.parentElement;
    if (!parent || parent.closest('script, style, [data-no-i18n]')) continue;
    const raw = node.nodeValue, key = raw.trim();
    if (!key || !hasWords(key)) continue;
    const tr = EN[key];
    if (tr != null) node.nodeValue = raw.replace(key, tr);
    else missing.add(key);
  }
  for (const el of root.querySelectorAll(ATTRS.map(a => `[${a}]`).join(','))) {
    if (el.closest('[data-no-i18n]')) continue;
    for (const a of ATTRS) {
      const v = el.getAttribute(a);
      if (!v || !hasWords(v)) continue;
      if (EN[v] != null) el.setAttribute(a, EN[v]);
      else missing.add(v);
    }
  }
}

translateDom(document.body);
document.title = 'Driftless';
