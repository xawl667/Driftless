import { t, pct } from './i18n.js';
import { createPadView } from './pad2d.js';
import { send, onMessage } from './bridge.js';
import { initRemap } from './remap.js';
import { initActions } from './actions.js';
import iconUsb from 'lucide-static/icons/usb.svg';
import iconBluetooth from 'lucide-static/icons/bluetooth.svg';
import iconWifi from 'lucide-static/icons/wifi.svg';
import iconCheck from 'lucide-static/icons/circle-check.svg';

const $ = id => document.getElementById(id);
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
const TOGGLES = ['startWithWindows', 'closeToTray', 'lowBatteryAlert', 'balanceBrightness', 'autoUpdate'];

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
    renderControls();
    renderPads(true);
    renderHome(true);
  }
  if (msg.type === 'wallpaper') { wallpaper = msg; if (settings) renderBackground(); }
  if (msg.type === 'state') onState(msg);
});

function onState(msg) {
  pads = msg.pads;
  const main = pads[0];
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
  remap.onState(msg);
  actions.onState(msg);
}

// ---------- accueil : la manette ----------
let homeKey = '';
function renderHome(force = false) {
  if (!settings) return;
  const main = pads[0];
  const model = main ? main.model : settings.previewModel;
  const key = [main?.id, main?.model, main?.connection, settings.previewModel, overrideOpen].join('|');
  if (key === homeKey && !force) return;
  homeKey = key;

  scene.setModel(model).then(() => $('loader').classList.add('done'));
  $('picker').hidden = !!main;
  $('homeTitle').hidden = !main;
  document.querySelectorAll('#picker .model-card').forEach(b => b.classList.toggle('active', b.dataset.model === settings.previewModel));
  if (main) {
    $('padName').textContent = MODEL_NAMES[main.model] ?? t('Manette');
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
  b.onclick = () => { settings.previewModel = b.dataset.model; commit(); renderHome(true); };
});

// ---------- liste des manettes ----------
let padsKey = '';
function renderPads(force = false) {
  if (!settings) return;
  const key = JSON.stringify(pads.map(p => [p.id, p.model, p.connection, p.profile, p.input.battery, p.input.charging]))
    + settings.profiles.map(p => p.id + p.name).join() + settings.activeProfile;
  document.querySelectorAll('.pad-led').forEach((el, i) => { if (pads[i]) el.style.color = css(pads[i].color); });
  if (key === padsKey && !force) return;
  padsKey = key;

  $('padsEmpty').hidden = pads.length > 0;
  const list = $('padList');
  list.innerHTML = '';
  for (const p of pads) {
    const row = document.createElement('div');
    row.className = 'pad-row';
    const bat = p.input.battery;
    row.innerHTML = `
      <i class="pad-led" style="color:${css(p.color)}"></i>
      <div class="pad-name">${MODEL_NAMES[p.model] ?? t('Manette')}<span class="conn">${connectionHtml(p.connection)}</span>${pads.length > 1 ? `<span class="tag">${t('J{n}', { n: p.slot + 1 })}</span>` : ''}</div>
      <div class="pad-meta">${bat == null ? t('Batterie…') : `
        <div class="battery-track"><div class="battery-fill ${bat <= 20 && !p.input.charging ? 'low' : ''}" style="width:${bat}%"></div></div>
        ${p.input.charging ? (bat >= 100 ? t('Chargée') : t('{n} · en charge', { n: pct(bat) })) : pct(bat)}`}
      </div>`;
    const select = document.createElement('select');
    select.className = 'pad-profile';
    select.title = t('Profil de cette manette');
    const assigned = settings.assignments[p.key];
    select.innerHTML = `<option value="">${t('Profil actif ({name})', { name: escapeHtml(active().name) })}</option>` +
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

// onglets
document.querySelectorAll('#tabs button').forEach(b => {
  b.onclick = () => {
    document.querySelectorAll('#tabs button').forEach(x => x.classList.toggle('active', x === b));
    document.querySelectorAll('.tab').forEach(t => { t.hidden = t.dataset.tab !== b.dataset.tab; });
    $('panel').scrollTop = 0;
  };
});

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
$('renameProfile').onclick = async () => {
  const name = await ask(t('Renommer le profil'), active().name);
  if (name) editProfile(p => { p.name = name; });
};
$('deleteProfile').onclick = () => {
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
  appliedTheme = theme;
  document.documentElement.dataset.theme = theme;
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
  let url = '', color = '#000';
  if (mode === 'image' && settings.backgroundVersion > 0) url = `user/background?v=${settings.backgroundVersion}`;
  if (mode === 'wallpaper') {
    if (wallpaper.hasImage) url = `user/wallpaper?v=${wallpaper.version}`;
    else color = wallpaper.color;
  }
  const keyBg = url + color;
  if (keyBg !== shownBg) {
    shownBg = keyBg;
    $('bg').style.backgroundImage = url ? `url("${url}")` : 'none';
    $('bg').style.backgroundColor = color;
  }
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
    const prof = $('profiles');
    prof.innerHTML = '';
    for (const pr of settings.profiles) {
      const b = document.createElement('button');
      b.className = 'chip' + (pr.id === p.id ? ' active' : '');
      b.innerHTML = `<i style="background:${css(hsvToRgb(pr.h, pr.s, 100))}"></i>${escapeHtml(pr.name)}`;
      b.onclick = () => { settings.activeProfile = pr.id; commit(); };
      b.ondblclick = () => $('renameProfile').click();
      prof.appendChild(b);
    }
    const add = document.createElement('button');
    add.className = 'chip add'; add.textContent = t('+ Nouveau'); add.onclick = addProfile;
    prof.appendChild(add);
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
  document.querySelectorAll('#language button').forEach(b => b.classList.toggle('active', b.dataset.lang === (settings.language ?? 'system')));
  remap.render();
  actions.render();
  applyTheme();
  renderBackground();
  panel.scrollTop = scroll;
}

// ---------- phase 2 : remap, sticks, jeux ----------
const remap = initRemap({ $, getSettings: () => settings, active, commit, editProfile, send, onMessage, escapeHtml });
const actions = initActions({ $, getSettings: () => settings, active, commit, editProfile, send, onMessage });

setTimeout(() => $('hint').classList.add('hide'), 10000);
send({ type: 'ready' });
