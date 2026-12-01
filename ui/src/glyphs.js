// Icônes PlayStation (✕ ○ □ △ et flèches) à la place des mots « Croix », « Rond »…
import { t } from './i18n.js';

const COLORS = { cross: '#7aa7ff', circle: '#ff6b6b', square: '#f08ad6', triangle: '#46d3a5' };
const SHAPES = {
  cross: '<path d="M5 5l10 10M15 5L5 15"/>',
  circle: '<circle cx="10" cy="10" r="5.6"/>',
  square: '<rect x="4.6" y="4.6" width="10.8" height="10.8"/>',
  triangle: '<path d="M10 3.8l6.6 11.4H3.4z"/>',
};

/** Disposition de la manette affichée : playstation (✕ ○ □ △), xbox (A B X Y, LB, RB…) ou nintendo (B A Y X, L, R, ZL…). */
let family = 'playstation';
export const setFamily = f => { family = f || 'playstation'; };
export const getFamily = () => family;

// lettres à la même position physique (cross = bouton du bas) : A chez Xbox, B chez Nintendo
const LETTERS = {
  xbox: { cross: ['A', '#5fd07a'], circle: ['B', '#ef6461'], square: ['X', '#5b9cf0'], triangle: ['Y', '#e8c24f'] },
  nintendo: { cross: ['B', '#c9ced8'], circle: ['A', '#c9ced8'], square: ['Y', '#c9ced8'], triangle: ['X', '#c9ced8'] },
};
const LABELS = {
  xbox: {
    l1: 'LB', r1: 'RB', l2: 'LT', r2: 'RT', l3: 'LS · clic stick gauche', r3: 'RS · clic stick droit',
    share: 'View / Select', options: 'Menu / Start', ps: 'Home', l4: 'L4', r4: 'R4',
  },
  nintendo: {
    l1: 'L', r1: 'R', l2: 'ZL', r2: 'ZR', l3: 'Clic stick gauche', r3: 'Clic stick droit',
    share: '−', options: '+', ps: 'Home', touchpad: 'Capture',
  },
};
const letter = name => LETTERS[family]?.[name];
/** Nom d'une commande selon la disposition (texte français, à passer à t()). */
export const familyLabel = (name, fallback) => letter(name)?.[0] ?? LABELS[family]?.[name] ?? fallback;

/** Version texte (pour les listes déroulantes, qui n'acceptent pas d'images). */
export const TEXT = { cross: '✕', circle: '○', square: '□', triangle: '△', up: '↑', down: '↓', left: '←', right: '→' };

const NAMES = { cross: 'Croix', circle: 'Rond', square: 'Carré', triangle: 'Triangle', up: 'Haut', down: 'Bas', left: 'Gauche', right: 'Droite' };

/** Icône colorée (HTML) pour une touche ; sinon le libellé fourni. */
export function iconHtml(name, fallback = '') {
  if (letter(name)) {
    const [l, c] = letter(name);
    return `<span class="xb-ico" style="color:${c}" aria-label="${l}">${l}</span>`;
  }
  if (SHAPES[name]) {
    return `<svg class="ps-ico" viewBox="0 0 20 20" style="color:${COLORS[name]}" role="img" aria-label="${t(NAMES[name])}">${SHAPES[name]}</svg>`;
  }
  if (TEXT[name]) return `<span class="ps-arrow" aria-label="${t(NAMES[name])}">${TEXT[name]}</span>`;
  return fallback.replace(/[&<>]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' }[c]));
}

/** Symbole texte si la touche en a un, sinon le libellé fourni. */
export const plain = (name, fallback) => letter(name)?.[0] ?? TEXT[name] ?? fallback;
