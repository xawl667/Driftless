import { t, pct } from './i18n.js';
import { createPadView } from './pad2d.js';
import { setFamily } from './glyphs.js';
import { send, onMessage } from './bridge.js';
import { initRemap } from './remap.js';
import { initActions } from './actions.js';
import { initSetup } from './setup.js';
import iconUsb from 'lucide-static/icons/usb.svg';
import iconBluetooth from 'lucide-static/icons/bluetooth.svg';
import iconWifi from 'lucide-static/icons/wifi.svg';
import iconCheck from 'lucide-static/icons/circle-check.svg';
import iconSettings from 'lucide-static/icons/settings.svg';
import iconBack from 'lucide-static/icons/arrow-left.svg';
import iconChevron from 'lucide-static/icons/chevron-down.svg';
import iconTick from 'lucide-static/icons/check.svg';
import iconCharging from 'lucide-static/icons/zap.svg';

const $ = id => document.getElementById(id);
// thème connu par le cœur avant le chargement : la première image a déjà les bonnes couleurs
if (window.__theme) document.documentElement.dataset.theme = window.__theme;
// « Réduire les animations » (réglage de Driftless) : connu avant la première image pour l'écran de lancement
const reducedMotion = () => document.documentElement.classList.contains('reduce-motion');
if (window.__reduceMotion) document.documentElement.classList.add('reduce-motion');

// ---------- lancement : le D se dessine, puis s'efface dès que l'interface est prête ----------
const SPLASH_MIN = 2250;   // temps pour voir l'animation en entier (ms depuis l'ouverture de la page)
let splashGone = false;
if (sessionStorage.getItem('splashSeen')) { $('splash').classList.add('instant'); splashGone = true; }
sessionStorage.setItem('splashSeen', '1');
function splashReady() {
  if (splashGone) return;
  splashGone = true;
  setTimeout(() => {
    $('splash').classList.add('done');
    setTimeout(() => $('splash').remove(), 800);
  }, Math.max(0, SPLASH_MIN - performance.now()));
}
setTimeout(splashReady, 4000); // filet de sécurité si le dessin tarde
/** Change l'affichage en fondu (thème, fond) ; sans effet la première fois. */
const fade = (fn, animate) => (animate && document.startViewTransition && !reducedMotion()
  ? document.startViewTransition(fn) : fn());
const PRESETS = [
  '#0050ff', '#00b4ff', '#00ffd0', '#00ff40', '#b4ff00',
  '#ffd000', '#ff5a00', '#ff0000', '#ff0080', '#c800ff', '#6a00ff',
];
const EFFECT_HINTS = {
  fixed: '',
  breath: 'La lumière monte et descend doucement.',
  rainbow: 'Fait défiler toutes les couleurs.',
  pulse: 'Double battement, comme un cœur.',
  battery: 'Vert quand la batterie est pleine, rouge quand elle est vide. Pulse pendant la charge.',
  candle: 'Scintille comme une flamme. Essaie un orange.',
  police: 'Flashs alternés entre les deux couleurs.',
  gradient: 'Glisse en douceur entre les deux couleurs.',
  music: 'Suit le son du PC (musique, jeu, vidéo), quel que soit le logiciel.',
  ambilight: 'Reprend la couleur dominante de l\'écran principal. Les jeux en plein écran exclusif peuvent rester noirs : préfère le mode « plein écran fenêtré ».',
};
const MUSIC_HINTS = {
  pulse: 'La luminosité suit le volume.',
  spectrum: 'Basses dans la première couleur, aigus dans la deuxième.',
  beat: 'Change de couleur à chaque battement.',
};
const MODEL_NAMES = { ds4: 'DualShock 4', dualsense: 'DualSense' };
const CONNECTIONS = {
  usb: { label: 'USB', icon: iconUsb },
  bluetooth: { label: 'Bluetooth', icon: iconBluetooth },
  wireless: { label: 'Sans fil', icon: iconWifi },
  connected: { label: 'Connectée', icon: iconCheck },
};
const TOGGLES = ['startWithWindows', 'closeToTray', 'lowBatteryAlert', 'balanceBrightness', 'reduceMotion', 'discordPresence', 'autoUpdate'];

// ---------- couleurs ----------
function hsvToRgb(h, s, v) {
  s /= 100; v /= 100;
  const f = n => { const k = (n + h / 60) % 6; return v - v * s * Math.max(0, Math.min(k, 4 - k, 1)); };
  return [f(5), f(3), f(1)].map(x => Math.round(x * 255));
}
function hexToHsv(hex) {
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255);
  const max = Math.max(r, g, b), d = max - Math.min(r, g, b);
  let h = 0;
  if (d) h = max === r ? ((g - b) / d) % 6 : max === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return { h: Math.round((h * 60 + 360) % 360), s: Math.round(max ? (d / max) * 100 : 0), b: Math.round(max * 100) };
}
const toHex = rgb => '#' + rgb.map(x => x.toString(16).padStart(2, '0')).join('').toUpperCase();
const css = rgb => `rgb(${rgb.join(',')})`;
const escapeHtml = s => s.replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const connectionHtml = c => {
  const info = CONNECTIONS[c] ?? CONNECTIONS.connected;
  return `<span class="conn-icon">${info.icon}</span>${t(info.label)}`;
};

// ---------- manette 2D (vue de face fixe) ----------
const scene = createPadView($('pad'));
window.__driftless = { scene };

// ---------- réglages ----------
let settings = null;
let lastLocalEdit = 0;
let sendQueued = false;

const active = () => settings.profiles.find(p => p.id === settings.activeProfile) ?? settings.profiles[0];

/** Envoie au plus une fois par image : le voyant suit le curseur en temps réel sans saturer le cœur. */
function commit() {
  lastLocalEdit = performance.now();
  renderControls();
  if (sendQueued) return;
  sendQueued = true;
  requestAnimationFrame(() => { sendQueued = false; send({ type: 'settings', settings }); });
}
const editProfile = fn => { fn(active()); commit(); };

// ---------- messages du cœur ----------
let pads = [];
let wallpaper = { version: 0, hasImage: false, color: '#000000' };
onMessage(msg => {
  if (msg.type === 'settings') {
    if (settings && performance.now() - lastLocalEdit < 400) return; // notre propre modification qui revient
    settings = msg.settings;
    setup.onSettings(settings);
    if (syncFamily()) remap.rebuild();
    renderControls();
    renderPads(true);
    renderHome(true);
  }
  if (msg.type === 'wallpaper') { wallpaper = msg; if (settings) renderBackground(); }
  if (msg.type === 'state') onState(msg);
  if (msg.type === 'supported') { supported = msg.pads; renderSupported(); }
});

// ---------- statut Discord (Réglages) ----------
function renderDiscord(d) {
  const el = $('discordStatus');
  if (!d || d.status === 'off') { el.hidden = true; return; }
  const [text, cls] = d.status === 'error' ? [t('Discord a refusé le statut : {e}', { e: d.error ?? '?' }), 'err']
    : d.status === 'waiting' ? [t("Discord n'est pas ouvert sur ce PC."), '']
    : d.showing ? [t('Visible sur ton profil Discord.'), 'ok'] : [t('Connecté à Discord.'), 'ok'];
  if (el.textContent !== text) el.textContent = text;
  el.className = 'discord-status' + (cls ? ' ' + cls : '');
  el.hidden = false;
}

// ---------- manettes compatibles (Réglages) ----------
let supported = [];
const FEATURES = {
  light: 'Lumière', playerLeds: 'LED joueur', rumble: 'Vibrations', battery: 'Batterie',
  touchpad: 'Pavé tactile', paddles: 'Palettes L4 / R4',
};
// modèles reconnus par Driftless (kind) -> ligne de la liste, pour marquer celles qui sont branchées
const SUPPORTED_KINDS = { DualSense: ['dualsense'], 'DualShock 4': ['ds4'] };
const isPlugged = s => pads.some(p =>
  (SUPPORTED_KINDS[s.name] ?? []).includes(p.kind) || p.name === s.name
  || (p.kind === 'xinput' && s.family === 'xbox' && s === supported.find(x => x.family === 'xbox'))
  || (p.kind === 'switchpro' && s.family === 'nintendo'));
let supportedKey = '';
function renderSupported() {
  const key = JSON.stringify(supported.map(isPlugged));
  if (key === supportedKey) return;
  supportedKey = key;
  $('supportedList').innerHTML = supported.map(s => `
    <div class="sup-row${isPlugged(s) ? ' plugged' : ''}">
      <div class="sup-head">
        <span class="sup-name">${escapeHtml(s.name)}</span>
        ${s.experimental ? `<span class="tag warn" title="${escapeHtml(t('Écrit d\'après la documentation, pas encore validé sur une vraie manette'))}">${t('Expérimental')}</span>` : ''}
        ${isPlugged(s) ? `<span class="tag ok">${t('Branchée')}</span>` : ''}
        <span class="sup-conn">${s.connections.map(c => `<span class="conn-icon" title="${t(CONNECTIONS[c].label)}">${CONNECTIONS[c].icon}</span>`).join('')}</span>
      </div>
      ${s.detail ? `<div class="sup-detail">${escapeHtml(s.detail)}</div>` : ''}
      ${s.features.length ? `<div class="sup-features">${s.features.map(f => `<span>${t(FEATURES[f] ?? f)}</span>`).join('')}</div>` : ''}
    </div>`).join('');
}
$('showSupported').onclick = () => {
  openSettings();
  $('supportedCard').scrollIntoView({ behavior: 'smooth', block: 'start' });
};

let layoutKey = '';
// sans manette, la disposition suit le modèle choisi en aperçu
const PREVIEW_FAMILY = { xbox: 'xbox', nintendo: 'nintendo' };
/** Autre type de manette branché (ou aperçu changé) : noms des touches, lignes du remap et touches de l'auto-clic changent. */
function syncFamily() {
  const main = pads[0];
  const family = main ? main.family : PREVIEW_FAMILY[settings?.previewModel] ?? 'playstation';
  const lk = family + '|' + (main?.sources ?? []).join();
  if (lk === layoutKey) return false;
  layoutKey = lk;
  setFamily(family);
  return true;
}
function onState(msg) {
  pads = msg.pads;
  const main = pads[0];
  const layoutChanged = syncFamily();
  renderCaps();
  scene.setColor(main ? main.color : msg.preview);
  scene.setInput(main ? main.input : null);
  // actions actives sur la manette : on montre aussi ce que reçoit le jeu
  const padProfile = main && settings ? settings.profiles.find(p => p.id === main.profile) : null;
  const actionsOn = !!(padProfile?.antiAfk?.enabled || padProfile?.turbo?.enabled);
  scene.setOutput(main?.output, main?.input, actionsOn);
  $('outputLegend').hidden = !actionsOn;
  const shown = main && main.profile === settings?.activeProfile ? main.color : msg.preview;
  $('previewSwatch').style.background = css(shown);
  const max = Math.max(...shown);
  const full = max ? shown.map(x => Math.round(x * 255 / max)) : [120, 126, 140];
  document.documentElement.style.setProperty('--c', css(full));
  renderPads();
  renderHome();
  renderSupported();
  renderDiscord(msg.discord);
  setup.onState();
  remap.onState(msg);
  actions.onState(msg);
  // après onState : remap et actions connaissent déjà la nouvelle manette
  if (layoutChanged) { remap.rebuild(); if (settings) renderControls(); }
}

// ---------- ce que savent faire les manettes branchées ----------
let tabChosen = false;   // l'utilisateur a déjà choisi un onglet : on ne le change plus pour lui
let capsKey = '';
function renderCaps() {
  const main = pads[0];
  const noLight = !!main && main.caps?.light === false;
  const anyLight = pads.some(p => p.caps?.light !== false);
  const key = [main?.id, noLight, anyLight, pads.some(p => p.caps?.playerLeds)].join('|');
  if (key === capsKey) return;
  const firstSeen = main?.id !== capsKey.split('|')[0];
  capsKey = key;
  $('noLightNote').hidden = !noLight;
  // le halo de la scène reprend la lumière de la manette : rien si elle n'en a pas
  document.body.classList.toggle('no-light', noLight);
  // la LED joueur n'existe que sur la DualSense : inutile de la proposer sans elle (sauf en aperçu)
  $('ledsSection').hidden = pads.length > 0 && !pads.some(p => p.caps?.playerLeds);
  const lightTab = document.querySelector('#tabs button[data-tab="light"]');
  lightTab.classList.toggle('dimmed', pads.length > 0 && !anyLight);
  // manette sans lumière qui arrive : on ouvre directement ce qui la concerne (les touches)
  if (firstSeen && noLight && !anyLight && !tabChosen && lightTab.classList.contains('active') && $('settingsHead').hidden)
    document.querySelector('#tabs button[data-tab="keys"]').click();
}

// ---------- accueil : la manette ----------
let homeKey = '';
let lastHomeId = null;
function renderHome(force = false) {
  if (!settings) return;
  const main = pads[0];
  const model = main ? main.model : settings.previewModel;
  const key = [main?.id, main?.model, main?.connection, settings.previewModel, overrideOpen].join('|');
  if (key === homeKey && !force) return;
  homeKey = key;

  scene.setModel(model).then(splashReady);
  // autre manette : son nom arrive en douceur
  if (main && lastHomeId && main.id !== lastHomeId)
    $('homeTitle').animate([{ opacity: 0, transform: 'translateY(6px)' }, { opacity: 1, transform: 'none' }], { duration: 380, easing: 'cubic-bezier(.2,.7,.2,1)' });
  lastHomeId = main?.id ?? lastHomeId;
  $('picker').hidden = !!main;
  $('homeTitle').hidden = !main;
  document.querySelectorAll('#picker .model-card').forEach(b => b.classList.toggle('active', b.dataset.model === settings.previewModel));
  if (main) {
    $('padName').textContent = main.name ?? MODEL_NAMES[main.model] ?? t('Manette');
    $('wrongModel').hidden = main.family !== 'playstation';
    $('padConn').innerHTML = connectionHtml(main.connection);
    const override = settings.modelOverrides[main.key] ?? '';
    $('modelOverride').hidden = !overrideOpen;
    document.querySelectorAll('#modelOverride button').forEach(b => b.classList.toggle('active', b.dataset.model === override));
  }
}
let overrideOpen = false;
$('wrongModel').onclick = () => { overrideOpen = !overrideOpen; renderHome(true); };
document.querySelectorAll('#modelOverride button').forEach(b => {
  b.onclick = () => {
    const main = pads[0];
    if (!main) return;
    if (b.dataset.model) settings.modelOverrides[main.key] = b.dataset.model;
    else delete settings.modelOverrides[main.key];
    overrideOpen = false;
    commit();
    renderHome(true);
  };
});
document.querySelectorAll('#picker .model-card').forEach(b => {
  b.onclick = () => {
    settings.previewModel = b.dataset.model;
    if (syncFamily()) remap.rebuild();
    commit();
    renderHome(true);
  };
});

// ---------- liste des manettes ----------
let padsKey = '';
function renderPads(force = false) {
  if (!settings) return;
  const key = JSON.stringify(pads.map(p => [p.id, p.model, p.name, p.connection, p.profile, p.input.battery, p.input.charging]))
    + settings.profiles.map(p => p.id + p.name).join() + settings.activeProfile;
  document.querySelectorAll('.pad-led').forEach((el, i) => { if (pads[i]) el.style.color = css(pads[i].color); });
  if (key === padsKey && !force) return;
  padsKey = key;

  $('padsEmpty').hidden = pads.length > 0;
  document.body.classList.toggle('no-pad', !pads.length);
  // une seule manette : son nom et sa batterie sont déjà sous le dessin, la liste ne sert qu'à lui donner un profil à part
  $('padsCard').hidden = pads.length === 1 && !settings.assignments[pads[0].key];
  $('padsCard').classList.toggle('list', pads.length > 0);
  document.body.classList.toggle('multi', pads.length > 0 && !$('padsCard').hidden);
  const main = pads[0];
  const mb = main?.input.battery;
  $('padBattery').hidden = mb == null;
  if (mb != null) {
    $('padBattery').innerHTML = `<i class="bat${mb <= 20 && !main.input.charging ? ' low' : ''}"><i style="width:${mb}%"></i></i>`
      + (main.input.charging ? `<span class="conn-icon">${iconCharging}</span>` : '') + pct(mb);
  }
  const list = $('padList');
  list.innerHTML = '';
  for (const p of pads) {
    const row = document.createElement('div');
    row.className = 'pad-row';
    const bat = p.input.battery;
    row.innerHTML = `
      <i class="pad-led${p.caps?.light === false ? ' none' : ''}" style="color:${css(p.color)}"></i>
      <div class="pad-name"><span class="pn">${escapeHtml(p.name ?? MODEL_NAMES[p.model] ?? t('Manette'))}</span><span class="conn">${connectionHtml(p.connection)}</span>${pads.length > 1 ? `<span class="tag">${t('J{n}', { n: p.slot + 1 })}</span>` : ''}</div>
      <div class="pad-meta">${bat == null ? (p.caps?.battery === false ? t('Filaire') : t('Batterie…')) : `
        <div class="battery-track"><div class="battery-fill ${bat <= 20 && !p.input.charging ? 'low' : ''}" style="width:${bat}%"></div></div>
        ${p.input.charging ? (bat >= 100 ? t('Chargée') : t('{n} · en charge', { n: pct(bat) })) : pct(bat)}`}
      </div>`;
    const select = document.createElement('select');
    select.className = 'pad-profile';
    select.title = t('Profil de cette manette');
    const assigned = settings.assignments[p.key];
    select.innerHTML = `<option value="">${t('Auto')} · ${escapeHtml(active().name)}</option>` +
      settings.profiles.map(pr => `<option value="${pr.id}" ${assigned === pr.id ? 'selected' : ''}>${escapeHtml(pr.name)}</option>`).join('');
    select.onchange = () => {
      if (select.value) settings.assignments[p.key] = select.value; else delete settings.assignments[p.key];
      commit();
      renderPads(true);
    };
    row.appendChild(select);
    list.appendChild(row);
  }
}

// ---------- panneau ----------
const swatches = $('swatches');
for (const hex of PRESETS) {
  const b = document.createElement('button');
  b.className = 'sw'; b.dataset.hex = hex; b.style.background = hex; b.title = hex.toUpperCase();
  b.onclick = () => editProfile(p => {
    const c = hexToHsv(hex);
    p.h = c.h; p.s = c.s; p.b = p.b || 100;
    if (p.effect === 'rainbow' || p.effect === 'battery') p.effect = 'fixed';
  });
  swatches.appendChild(b);
}
const custom = document.createElement('label');
custom.className = 'sw custom'; custom.title = t('Couleur personnalisée');
custom.innerHTML = '<input type="color">';
custom.querySelector('input').addEventListener('input', e => editProfile(p => Object.assign(p, hexToHsv(e.target.value))));
swatches.appendChild(custom);

$('hue').oninput = e => editProfile(p => { p.h = +e.target.value; });
$('sat').oninput = e => editProfile(p => { p.s = +e.target.value; });
$('bri').oninput = e => editProfile(p => { p.b = +e.target.value; });
$('speed').oninput = e => editProfile(p => { p.speed = +e.target.value; });
$('hue2').oninput = e => editProfile(p => { p.h2 = +e.target.value; });
$('sat2').oninput = e => editProfile(p => { p.s2 = +e.target.value; });
document.querySelectorAll('#effects button').forEach(b => {
  b.onclick = () => editProfile(p => { p.effect = b.dataset.effect; if (!p.b) p.b = 100; });
});
document.querySelectorAll('#leds button').forEach(b => {
  b.onclick = () => editProfile(p => { p.playerLed = +b.dataset.led; });
});
document.querySelectorAll('#musicMode button').forEach(b => {
  b.onclick = () => editProfile(p => { p.musicMode = b.dataset.mm; });
});

$('hex').addEventListener('input', e => {
  let v = e.target.value.trim();
  if (!v.startsWith('#')) v = '#' + v;
  const ok = /^#[0-9a-f]{6}$/i.test(v);
  e.target.classList.toggle('invalid', !ok && v.length === 7);
  if (ok) editProfile(p => Object.assign(p, hexToHsv(v)));
});
$('hex').addEventListener('blur', () => renderControls());
$('hex').addEventListener('keydown', e => { if (e.key === 'Enter') e.target.blur(); });

for (const id of TOGGLES) $(id).onchange = e => { settings[id] = e.target.checked; commit(); };

// la molette sur le panneau fait défiler le panneau
$('panel').addEventListener('wheel', e => e.stopPropagation(), { passive: true });
document.querySelectorAll('.pads, .home').forEach(el => el.addEventListener('wheel', e => e.stopPropagation(), { passive: true }));

// onglets (réglages du profil)
const showTab = name => {
  document.querySelectorAll('.tab').forEach(tb => { tb.hidden = tb.dataset.tab !== name; });
  $('panel').scrollTop = 0;
};
document.querySelectorAll('#tabs button').forEach(b => {
  b.addEventListener('click', e => { if (e.isTrusted) tabChosen = true; });
  b.onclick = () => {
    document.querySelectorAll('#tabs button').forEach(x => x.classList.toggle('active', x === b));
    showTab(b.dataset.tab);
  };
});

// réglages de l'app : vue à part, l'en-tête du profil s'efface
$('openSettings').innerHTML = iconSettings;
$('closeSettings').innerHTML = iconBack;
function openSettings() {
  $('panelHead').hidden = true;
  $('settingsHead').hidden = false;
  showTab('settings');
}
function closeSettings() {
  $('panelHead').hidden = false;
  $('settingsHead').hidden = true;
  showTab(document.querySelector('#tabs button.active')?.dataset.tab ?? 'light');
}
$('openSettings').onclick = openSettings;
$('closeSettings').onclick = closeSettings;
window.__openSettings = openSettings; // aperçu navigateur (?tab=settings)

// profils
async function ask(title, value) {
  const d = $('dialog');
  $('dialogTitle').textContent = title;
  $('dialogInput').value = value;
  d.showModal();
  $('dialogInput').select();
  return new Promise(res => d.addEventListener('close', () => res(d.returnValue === 'ok' ? $('dialogInput').value.trim() : null), { once: true }));
}
$('dialogInput').addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); $('dialog').close('ok'); } });

async function addProfile() {
  const name = await ask(t('Nouveau profil'), t('Profil {n}', { n: settings.profiles.length + 1 }));
  if (!name) return;
  // copie complète : le nouveau profil ne doit pas partager le remap ou les sticks du profil d'origine
  const p = { ...structuredClone(active()), id: Math.random().toString(36).slice(2, 10), name, games: [] };
  settings.profiles.push(p);
  settings.activeProfile = p.id;
  commit();
}
// menu des profils
$('profileChev').innerHTML = iconChevron;
function closeMenu() { $('profileMenu').hidden = true; $('profileBtn').classList.remove('open'); }
$('profileBtn').onclick = e => {
  e.stopPropagation();
  const open = $('profileMenu').hidden;
  $('profileMenu').hidden = !open;
  $('profileBtn').classList.toggle('open', open);
};
document.addEventListener('click', e => { if (!$('profileMenu').contains(e.target)) closeMenu(); });
document.addEventListener('keydown', e => { if (e.key === 'Escape') closeMenu(); });
$('newProfile').onclick = () => { closeMenu(); addProfile(); };

$('renameProfile').onclick = async () => {
  closeMenu();
  const name = await ask(t('Renommer le profil'), active().name);
  if (name) editProfile(p => { p.name = name; });
};
$('deleteProfile').onclick = () => {
  closeMenu();
  if (settings.profiles.length <= 1) return;
  const id = settings.activeProfile;
  settings.profiles = settings.profiles.filter(p => p.id !== id);
  for (const k of Object.keys(settings.assignments)) if (settings.assignments[k] === id) delete settings.assignments[k];
  settings.activeProfile = settings.profiles[0].id;
  commit();
};

$('quit').onclick = () => send({ type: 'quit' });

// ---------- langue (le cœur recharge l'interface dans la nouvelle langue) ----------
document.querySelectorAll('#language button').forEach(b => {
  b.onclick = () => { settings.language = b.dataset.lang; commit(); };
});

// ---------- mises à jour ----------
let update = null;
$('appVersion').textContent = 'Driftless ' + (window.__version ?? '');
$('updCheck').onclick = () => send({ type: 'checkUpdate' });
$('updInstall').onclick = () => { $('updInstall').disabled = true; send({ type: 'installUpdate' }); };
$('updNotes').onclick = () => send({ type: 'openReleasePage' });
function renderUpdate() {
  if (!update) return;
  const u = update;
  $('updVersion').textContent = t('Version installée : {v}', { v: u.current });
  $('updCheck').disabled = u.status === 'checking' || u.status === 'downloading';
  const texts = {
    checking: [t('Recherche en cours…'), ''],
    uptodate: [u.latest ? t('Tu as la dernière version.') : t('Tu as la dernière version (aucune version publiée pour l\'instant).'), 'ok'],
    downloading: [t('Téléchargement de la version {v}… {p}', { v: u.latest, p: pct(u.progress) }), ''],
    ready: [t('La version {v} est prête à être installée. Driftless redémarre en quelques secondes, tes réglages sont gardés.', { v: u.latest }), 'ok'],
    available: [t('La version {v} est disponible. La mise à jour automatique ne fonctionne qu\'avec Driftless.exe (pas en développement).', { v: u.latest }), 'warn'],
    error: [u.error || t('La recherche de mise à jour a échoué.'), 'err'],
  };
  const [text, cls] = texts[u.status] ?? ['', ''];
  $('updStatus').textContent = text;
  $('updStatus').className = 'status-line flush' + (cls ? ' ' + cls : '');
  $('updStatus').hidden = !text;
  $('updProgress').hidden = u.status !== 'downloading';
  $('updProgress').firstElementChild.style.width = (u.progress || 0) + '%';
  $('updActions').hidden = !(u.status === 'ready' || u.status === 'available');
  $('updInstall').hidden = u.status !== 'ready' || !u.canInstall;
  $('updInstall').disabled = false;
  $('updNotes').hidden = !u.url;
}
onMessage(msg => { if (msg.type === 'update') { update = msg.update; renderUpdate(); } });

// ---------- thème de l'interface (indépendant du fond de la scène) ----------
const systemDark = matchMedia('(prefers-color-scheme: dark)');
systemDark.addEventListener('change', () => settings && applyTheme());
let appliedTheme = '';
function applyTheme() {
  const dark = settings.uiTheme === 'dark' || (settings.uiTheme === 'system' && systemDark.matches);
  const theme = dark ? 'dark' : 'light';
  document.querySelectorAll('#uiTheme button').forEach(b => b.classList.toggle('active', b.dataset.theme === settings.uiTheme));
  if (theme === appliedTheme) return;
  const first = !appliedTheme;
  appliedTheme = theme;
  fade(() => { document.documentElement.dataset.theme = theme; renderBackground(); }, !first);
  send({ type: 'theme', dark });
}
document.querySelectorAll('#uiTheme button').forEach(b => {
  b.onclick = () => { settings.uiTheme = b.dataset.theme; commit(); };
});

// ---------- fond de la scène ----------
document.querySelectorAll('#bgMode button').forEach(b => {
  b.onclick = () => {
    if (b.dataset.bg === 'image' && !settings.backgroundVersion) return $('bgFile').click();
    settings.background = b.dataset.bg; commit();
  };
});
$('pickBg').onclick = () => $('bgFile').click();
$('bgFile').onchange = e => {
  const file = e.target.files[0];
  e.target.value = '';
  if (!file) return;
  if (file.size > 25 * 1024 * 1024) return alert(t('Image trop lourde (25 Mo maximum).'));
  const reader = new FileReader();
  reader.onload = () => send({ type: 'setBackground', dataUrl: reader.result });
  reader.readAsDataURL(file);
};
$('bgDimRange').oninput = e => { settings.backgroundDim = +e.target.value; commit(); };

let shownBg = '';
function renderBackground() {
  const mode = settings.background;
  let url = '', color = '';   // « Uni » : la couleur de la scène suit le thème (noir ou blanc)
  if (mode === 'image' && settings.backgroundVersion > 0) url = `user/background?v=${settings.backgroundVersion}`;
  if (mode === 'wallpaper') {
    if (wallpaper.hasImage) url = `user/wallpaper?v=${wallpaper.version}`;
    else color = wallpaper.color;
  }
  const keyBg = url + color;
  if (keyBg !== shownBg) {
    const first = !shownBg;          // premier affichage : pas de fondu
    shownBg = keyBg || 'plain';
    fade(() => {
      $('bg').style.backgroundImage = url ? `url("${url}")` : 'none';
      $('bg').style.backgroundColor = color;
    }, !first);
  }
  document.body.classList.toggle('stage-light', mode === 'black' && document.documentElement.dataset.theme === 'light');
  const hasPicture = mode !== 'black';
  $('bgDim').style.opacity = hasPicture ? settings.backgroundDim / 100 : 0;
  document.querySelectorAll('#bgMode button').forEach(b => b.classList.toggle('active', b.dataset.bg === mode));
  $('bgControls').hidden = mode !== 'image';
  $('bgDimRow').hidden = !hasPicture;
  $('bgDimRange').value = settings.backgroundDim;
  $('bgDimVal').textContent = pct(settings.backgroundDim);
  $('bgHint').textContent = mode === 'wallpaper'
    ? (wallpaper.hasImage ? t('Suit ton fond d\'écran Windows, et se met à jour quand il change.') : t('Ton bureau utilise une couleur unie : elle est reprise ici.'))
    : '';
}

// ---------- rendu des commandes ----------
let profilesKey = '';
function renderControls() {
  if (!settings) return;
  const panel = $('panel');
  const scroll = panel.scrollTop; // aucune mise à jour ne doit faire remonter le panneau
  const p = active();

  const pk = settings.profiles.map(pr => [pr.id, pr.name, pr.h, pr.s].join(':')).join('|') + '#' + settings.activeProfile;
  if (pk !== profilesKey) {
    profilesKey = pk;
    $('profileName').textContent = p.name;
    $('profileDot').style.background = css(hsvToRgb(p.h, p.s, 100));
    const prof = $('profiles');
    prof.innerHTML = '';
    for (const pr of settings.profiles) {
      const b = document.createElement('button');
      b.className = 'menu-item' + (pr.id === p.id ? ' active' : '');
      b.setAttribute('role', 'menuitemradio');
      b.innerHTML = `<i class="profile-dot" style="background:${css(hsvToRgb(pr.h, pr.s, 100))}"></i><span>${escapeHtml(pr.name)}</span>${pr.id === p.id ? `<span class="menu-check">${iconTick}</span>` : ''}`;
      b.onclick = () => { closeMenu(); settings.activeProfile = pr.id; commit(); };
      prof.appendChild(b);
    }
    $('deleteProfile').hidden = settings.profiles.length <= 1;
  }

  // ne pas réécrire la valeur d'un curseur que l'utilisateur est en train de tirer
  const setVal = (id, v) => { const el = $(id); if (document.activeElement !== el) el.value = v; };
  setVal('hue', p.h); setVal('sat', p.s); setVal('bri', p.b); setVal('speed', p.speed);
  setVal('hue2', p.h2); setVal('sat2', p.s2);
  $('briVal').textContent = pct(Math.round(p.b));
  const root = document.documentElement.style;
  root.setProperty('--h', p.h); root.setProperty('--h2', p.h2);
  $('swatch2').style.background = css(hsvToRgb(p.h2, p.s2, 100));
  if (document.activeElement !== $('hex')) { $('hex').value = toHex(hsvToRgb(p.h, p.s, 100)); $('hex').classList.remove('invalid'); }

  const cur = toHex(hsvToRgb(p.h, p.s, 100)).toLowerCase();
  document.querySelectorAll('.sw[data-hex]').forEach(el => el.classList.toggle('sel', el.dataset.hex === cur && p.effect !== 'rainbow'));
  document.querySelectorAll('#effects button').forEach(b => b.classList.toggle('active', b.dataset.effect === p.effect));
  document.querySelectorAll('#leds button').forEach(b => b.classList.toggle('active', +b.dataset.led === p.playerLed));
  const music = p.effect === 'music', ambi = p.effect === 'ambilight';
  $('effectHint').textContent = [EFFECT_HINTS[p.effect], music ? MUSIC_HINTS[p.musicMode] : ''].filter(Boolean).map(h => t(h)).join(' ');
  $('speedRow').hidden = p.effect === 'fixed' || p.effect === 'battery';
  $('speedLabel').textContent = t(music ? 'Sensibilité' : ambi ? 'Réactivité' : 'Vitesse');
  $('musicMode').hidden = !music;
  document.querySelectorAll('#musicMode button').forEach(b => b.classList.toggle('active', b.dataset.mm === p.musicMode));
  $('color2Row').hidden = !(p.effect === 'police' || p.effect === 'gradient' || (music && p.musicMode === 'spectrum'));
  // Ambilight : la couleur vient de l'écran, seule la luminosité reste réglable
  $('swatchesRow').hidden = ambi;
  $('hueRow').hidden = ambi; $('satRow').hidden = ambi;
  // Rythme : la teinte change toute seule, seule la saturation compte
  $('hueRow').hidden ||= music && p.musicMode === 'beat';

  for (const id of TOGGLES) $(id).checked = !!settings[id];
  document.documentElement.classList.toggle('reduce-motion', !!settings.reduceMotion);
  document.querySelectorAll('#language button').forEach(b => b.classList.toggle('active', b.dataset.lang === (settings.language ?? 'system')));
  remap.render();
  actions.render();
  applyTheme();
  renderBackground();
  syncRanges();
  panel.scrollTop = scroll;
}

/** Remplit les curseurs jusqu'à leur valeur (la piste seule ne dit pas où on en est). */
const fillRange = r => r.style.setProperty('--p', ((r.value - r.min) / (r.max - r.min) * 100) + '%');
const syncRanges = () => document.querySelectorAll('input[type=range]').forEach(fillRange);
document.addEventListener('input', e => { if (e.target.type === 'range') fillRange(e.target); });

// ---------- phase 2 : remap, sticks, jeux ----------
const remap = initRemap({ $, getSettings: () => settings, active, commit, editProfile, send, onMessage, escapeHtml });
const actions = initActions({ $, getSettings: () => settings, active, commit, editProfile, send, onMessage });
const setup = initSetup({ $, send, onMessage, getSettings: () => settings, commit, getPads: () => pads, escapeHtml });

setTimeout(() => $('hint').classList.add('hide'), 10000);
send({ type: 'ready' });
