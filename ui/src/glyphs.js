// Icônes PlayStation (✕ ○ □ △ et flèches) à la place des mots « Croix », « Rond »…
import { t } from './i18n.js';

const COLORS = { cross: '#7aa7ff', circle: '#ff6b6b', square: '#f08ad6', triangle: '#46d3a5' };
const SHAPES = {
  cross: '<path d="M5 5l10 10M15 5L5 15"/>',
  circle: '<circle cx="10" cy="10" r="5.6"/>',
  square: '<rect x="4.6" y="4.6" width="10.8" height="10.8"/>',
  triangle: '<path d="M10 3.8l6.6 11.4H3.4z"/>',
};

/** Version texte (pour les listes déroulantes, qui n'acceptent pas d'images). */
export const TEXT = { cross: '✕', circle: '○', square: '□', triangle: '△', up: '↑', down: '↓', left: '←', right: '→' };

const NAMES = { cross: 'Croix', circle: 'Rond', square: 'Carré', triangle: 'Triangle', up: 'Haut', down: 'Bas', left: 'Gauche', right: 'Droite' };

/** Icône colorée (HTML) pour une touche ; sinon le libellé fourni. */
export function iconHtml(name, fallback = '') {
  if (SHAPES[name]) {
    return `<svg class="ps-ico" viewBox="0 0 20 20" style="color:${COLORS[name]}" role="img" aria-label="${t(NAMES[name])}">${SHAPES[name]}</svg>`;
  }
  if (TEXT[name]) return `<span class="ps-arrow" aria-label="${t(NAMES[name])}">${TEXT[name]}</span>`;
  return fallback.replace(/[&<>]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' }[c]));
}

/** Symbole texte si la touche en a un, sinon le libellé fourni. */
export const plain = (name, fallback) => TEXT[name] ?? fallback;
