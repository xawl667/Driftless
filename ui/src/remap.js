import { iconHtml, plain, familyLabel, getFamily } from './glyphs.js';
import { t, num, pct } from './i18n.js';

// Phase 2 : remap des touches, sticks (zones mortes, drift), gâchettes, jeux associés aux profils.

const SOURCES = [
  ['cross', 'Croix'], ['circle', 'Rond'], ['square', 'Carré'], ['triangle', 'Triangle'],
  ['up', 'Haut'], ['down', 'Bas'], ['left', 'Gauche'], ['right', 'Droite'],
  ['l1', 'L1'], ['r1', 'R1'], ['l2', 'L2'], ['r2', 'R2'],
  ['l3', 'L3 · clic stick gauche'], ['r3', 'R3 · clic stick droit'],
  ['share', 'Share / Create'], ['options', 'Options'], ['ps', 'Bouton PS'], ['touchpad', 'Clic pavé tactile'], ['mic', 'Micro (DualSense)'],
  ['l4', 'L4 · bouton supplémentaire'], ['r4', 'R4 · bouton supplémentaire'],
];
// sans manette branchée : les commandes d'une manette PlayStation
// sans manette branchée : commandes de la disposition affichée en aperçu
const ALL = SOURCES.map(([k]) => k).filter(k => k !== 'l4' && k !== 'r4');
const PREVIEW_SOURCES = {
  playstation: ALL,
  xbox: ALL.filter(k => k !== 'touchpad' && k !== 'mic'),
  nintendo: ALL.filter(k => k !== 'mic'),
};
const LABEL = Object.fromEntries(SOURCES);
const XBOX = {
  cross: 'A', circle: 'B', square: 'X', triangle: 'Y', l1: 'LB', r1: 'RB', l2: 'LT', r2: 'RT', l3: 'LS', r3: 'RS',
  share: 'Back', options: 'Start', ps: 'Guide', touchpad: 'Back', up: '↑', down: '↓', left: '←', right: '→',
};
// aucune manette virtuelle n'a de bouton micro ni de boutons supplémentaires
const PAD_TARGETS = SOURCES.map(([k]) => k).filter(k => !['mic', 'l4', 'r4'].includes(k));
/** Libellé d'une commande selon la disposition de la manette branchée. */
const labelOf = k => t(familyLabel(k, LABEL[k]));

const KEYS = [
  ...'ABCDEFGHIJKLMNOPQRSTUVWXYZ'.split('').map(c => [c.charCodeAt(0), c]),
  ...'0123456789'.split('').map(c => [c.charCodeAt(0), c]),
  [32, 'Espace'], [13, 'Entrée'], [27, 'Échap'], [9, 'Tab'], [8, 'Retour arrière'],
  [160, 'Maj gauche'], [162, 'Ctrl gauche'], [164, 'Alt gauche'],
  [38, 'Flèche haut'], [40, 'Flèche bas'], [37, 'Flèche gauche'], [39, 'Flèche droite'],
  [45, 'Inser'], [46, 'Suppr'], [36, 'Début'], [35, 'Fin'], [33, 'Page préc.'], [34, 'Page suiv.'],
  ...Array.from({ length: 12 }, (_, i) => [112 + i, 'F' + (i + 1)]),
];
const MOUSE = [['mouse:left', 'Clic gauche'], ['mouse:right', 'Clic droit'], ['mouse:middle', 'Clic molette']];

const STICK_DEFAULT = { inner: 0.06, outer: 0.97, anti: 0, curve: 1, shape: 'radial', centerX: 0, centerY: 0, invertY: false };
const TRIGGER_DEFAULT = { inner: 0.02, outer: 0.98 };

export function initRemap({ $, getSettings, active, commit, editProfile, send, onMessage, escapeHtml }) {
  let pads = [];
  let virt = null;
  let calibrating = {};   // stick -> fin prévue
  let autoNote = '', autoNoteAt = 0;

  const isOn = name => name && document.querySelector(`.tab[data-tab="${name}"]`)?.hidden === false;

  // ---------- manette virtuelle / HidHide ----------
  $('virtualPad').onchange = e => { getSettings().virtualPad = e.target.checked; commit(); };
  $('hideController').onchange = e => { getSettings().hideController = e.target.checked; commit(); };
  document.querySelectorAll('#virtualType button').forEach(b => {
    b.onclick = () => { getSettings().virtualType = b.dataset.vt; commit(); };
  });

  function renderStatus() {
    const s = getSettings();
    if (!s || !virt) return;
    const type = s.virtualType === 'ds4' ? 'DualShock 4' : 'Xbox 360';
    let text = '', cls = '';
    const main = pads[0];
    const changes = Object.keys(active()?.mapping ?? {}).length;
    if (!s.virtualPad && changes) {
      text = t('Désactivé : tes changements de touches n\'arrivent pas aux jeux. Active le remap ci-dessus.'); cls = 'warn';
    } else if (!s.virtualPad && main && main.family !== 'playstation' && main.kind !== 'xinput') {
      // manettes D-input (8BitDo en mode B, Switch Pro…) : presque aucun jeu PC ne les gère telles quelles
      text = t('Désactivé : la plupart des jeux ne reconnaissent pas cette manette telle quelle. Active le remap pour qu\'ils voient une manette Xbox 360.'); cls = 'warn';
    } else if (!s.virtualPad) text = t('Désactivé : les jeux voient ta vraie manette, sans remap ni zones mortes.');
    else if (virt.status === 'missing') { text = t('Pilote ViGEmBus introuvable. Installe-le depuis github.com/nefarius/ViGEmBus puis relance Driftless.'); cls = 'err'; }
    else if (virt.status === 'error') { text = t('Erreur de la manette virtuelle : {e}', { e: virt.error ?? t('inconnue') }); cls = 'err'; }
    else if (virt.count > 0) { text = t('Actif : les jeux voient une manette {type}.', { type }); cls = 'ok'; }
    else text = t('En attente d\'une manette branchée…');
    // message de l'activation automatique, quelques secondes
    if (autoNote && performance.now() - autoNoteAt < 6000) { text = autoNote; cls = 'ok'; }
    setStatus('vStatus', text, cls);

    const h = virt.hidhide;
    $('hideController').disabled = !h.installed;
    let ht = '', hc = '';
    if (!h.installed) ht = t('HidHide n\'est pas installé : certains jeux verront deux manettes.');
    else if (h.busy) ht = t('Application des réglages HidHide…');
    else if (s.hideController && !s.virtualPad) ht = t('S\'activera avec le remap.');
    else if (s.hideController && h.hidden > 0 && h.cloaked) { ht = t('Ta vraie manette est cachée aux jeux.'); hc = 'ok'; }
    else if (s.hideController) ht = t('En attente d\'une manette branchée…');
    if (h.installed && h.others > 0 && (s.hideController || h.cloaked)) {
      ht += (ht ? ' ' : '') + (h.others > 1
        ? t('{n} autres appareils déjà réglés dans HidHide sont aussi cachés tant que le masquage est actif.', { n: h.others })
        : t('1 autre appareil déjà réglé dans HidHide est aussi caché tant que le masquage est actif.'));
      if (!hc) hc = 'warn';
    }
    setStatus('hideStatus', ht, hc);

    // jeu au premier plan
    const ga = $('gameActive');
    if (virt.game) {
      const prof = s.profiles.find(p => p.id === virt.gameProfile);
      ga.hidden = false;
      ga.textContent = t('Jeu détecté : {game} → profil « {name} »', { game: virt.game, name: prof?.name ?? '?' });
    } else ga.hidden = true;
  }

  function setStatus(id, text, cls) {
    const el = $(id);
    if (el.textContent !== text) el.textContent = text;
    el.className = 'status-line' + (cls ? ' ' + cls : '');
    el.hidden = !text;
  }

  onMessage(msg => {
    if (msg.type === 'hidhide' && !msg.payload.ok) {
      setStatus('hideStatus', msg.payload.action === 'hide'
        ? t('Le masquage n\'a pas pu être appliqué (autorisation refusée ?). Ta manette reste visible.')
        : t('Impossible de rendre la manette visible. Réessaie, ou ouvre « HidHide Configuration Client ».'), 'err');
      if (msg.payload.action === 'hide') { getSettings().hideController = false; commit(); }
    }
    if (msg.type === 'calibrated') onCalibrated(msg.payload);
    if (msg.type === 'apps') fillApps(msg.apps);
  });

  // ---------- remap des touches ----------
  function targetOptions(selected) {
    const s = getSettings();
    const xbox = s.virtualType !== 'ds4';
    const opt = (v, l) => `<option value="${v}"${v === selected ? ' selected' : ''}>${escapeHtml(l)}</option>`;
    const sonyNames = getFamily() === 'playstation';
    return `<optgroup label="${t('Manette')}">${PAD_TARGETS.map(k => opt('pad:' + k, plain(k, labelOf(k).split(' · ')[0]) + (sonyNames && xbox && XBOX[k] && !'↑↓←→'.includes(XBOX[k]) ? `  (${XBOX[k]})` : ''))).join('')}
      ${opt('none', t('Désactivée'))}</optgroup>
      <optgroup label="${t('Clavier')}">${KEYS.map(([vk, l]) => opt('key:' + vk, t(l))).join('')}</optgroup>
      <optgroup label="${t('Souris')}">${MOUSE.map(([v, l]) => opt(v, t(l))).join('')}</optgroup>`;
  }

  let mapKey = '';
  function renderMapping() {
    const s = getSettings();
    const p = active();
    const main = pads[0];
    const avail = main?.sources ?? PREVIEW_SOURCES[getFamily()] ?? ALL;
    const key = p.id + JSON.stringify(p.mapping) + s.virtualType + getFamily() + avail.join();
    if (key === mapKey) return;
    mapKey = key;
    const list = $('mapList');
    list.innerHTML = '';
    for (const [src] of SOURCES) {
      if (!avail.includes(src)) continue;
      const label = labelOf(src);
      // par défaut : la même commande ; L4 / R4 n'ont pas d'équivalent sur la manette virtuelle, donc « Désactivée »
      const def = PAD_TARGETS.includes(src) ? 'pad:' + src : 'none';
      const target = p.mapping[src] ?? def;
      const row = document.createElement('label');
      row.className = 'map-row' + (p.mapping[src] ? ' changed' : '');
      row.innerHTML = `<i class="press-dot" data-src="${src}"></i><span class="map-src">${iconHtml(src, label)}</span><select>${targetOptions(target)}</select>`;
      row.querySelector('select').onchange = e => {
        const s = getSettings();
        const changed = e.target.value !== def;
        // un remap ne sert à rien sans la manette virtuelle : on l'active pour l'utilisateur
        if (changed && !s.virtualPad) {
          s.virtualPad = true;
          if (main?.family !== 'playstation') s.virtualType = 'xbox360';
          autoNote = t('Remap activé automatiquement : il est nécessaire pour que ce changement arrive au jeu.');
          autoNoteAt = performance.now();
          setTimeout(renderStatus, 6100);
        }
        editProfile(pr => {
          if (changed) pr.mapping[src] = e.target.value;
          else delete pr.mapping[src];
        });
      };
      list.appendChild(row);
    }
  }
  $('resetMapping').onclick = () => editProfile(p => { p.mapping = {}; });

  // ---------- sticks ----------
  const SLIDERS = [
    ['inner', 'Zone morte', 0, 50, v => pct(v), 100],
    ['outer', 'Zone extérieure', 50, 100, v => pct(v), 100],
    ['anti', 'Anti-zone morte', 0, 50, v => pct(v), 100],
    ['curve', 'Courbe de réponse', 30, 300, v => t(v === 100 ? 'linéaire' : v < 100 ? 'plus nerveuse' : 'plus précise') + ` · ${num(v / 100, 1)}`, 100],
  ];

  function buildSticks() {
    const box = $('stickPanels');
    box.innerHTML = '';
    for (const [stick, title] of [['left', t('Stick gauche')], ['right', t('Stick droit')]]) {
      const prop = stick === 'left' ? 'leftStick' : 'rightStick';
      const sec = document.createElement('div');
      sec.className = 'section stick-panel';
      sec.innerHTML = `
        <div class="eyebrow">${title} <span class="profile-actions"><button data-act="cal">${t('Calibrer le drift')}</button><button data-act="reset">${t('Réinitialiser')}</button></span></div>
        <div class="stick-row">
          <canvas width="300" height="300" data-stick="${stick}"></canvas>
          <div class="stick-readout">
            <div><i class="lg raw"></i>${t('Manette')} <b data-v="raw">–</b></div>
            <div><i class="lg out"></i>${t('Envoyé')} <b data-v="out">–</b></div>
            <div class="muted" data-v="center"></div>
          </div>
        </div>
        <div class="cal-msg" data-v="cal" hidden></div>
        <div class="sliders">${SLIDERS.map(([k, l, min, max]) => `
          <label><span class="eyebrow">${t(l)} <b data-val="${k}"></b></span><input type="range" min="${min}" max="${max}" data-k="${k}"></label>`).join('')}
        </div>
        <div class="segmented shape" style="margin-top:12px">
          <button data-shape="radial">${t('Zone ronde')}</button><button data-shape="axial">${t('Zone en croix')}</button>
        </div>
        <label class="toggle" style="margin-top:12px"><input type="checkbox" data-k="invertY"><i></i><span>${t('Inverser l\'axe vertical')}</span></label>`;
      sec.querySelectorAll('input[type=range]').forEach(r => {
        r.oninput = () => editProfile(p => { p[prop][r.dataset.k] = +r.value / 100; });
      });
      sec.querySelector('[data-k=invertY]').onchange = e => editProfile(p => { p[prop].invertY = e.target.checked; });
      sec.querySelectorAll('[data-shape]').forEach(b => { b.onclick = () => editProfile(p => { p[prop].shape = b.dataset.shape; }); });
      sec.querySelector('[data-act=reset]').onclick = () => editProfile(p => { p[prop] = { ...STICK_DEFAULT }; });
      sec.querySelector('[data-act=cal]').onclick = () => startCalibration(stick, sec);
      sec.dataset.stick = stick;
      sec.dataset.family = getFamily();
      box.appendChild(sec);
    }

    const tbox = $('triggerPanels');
    tbox.innerHTML = '';
    for (const [name, title] of [['l2', familyLabel('l2', 'L2')], ['r2', familyLabel('r2', 'R2')]]) {
      const prop = name === 'l2' ? 'l2Trigger' : 'r2Trigger';
      const row = document.createElement('div');
      row.className = 'trigger-panel';
      row.dataset.trigger = name;
      row.innerHTML = `
        <div class="trigger-head"><b>${title}</b><div class="trigger-bar"><i class="raw"></i><i class="out"></i></div><span data-v="pct">${pct(0)}</span></div>
        <div class="sliders two">
          <label><span class="eyebrow">${t('Zone morte')} <b data-val="inner"></b></span><input type="range" min="0" max="50" data-k="inner"></label>
          <label><span class="eyebrow">${t('Zone extérieure')} <b data-val="outer"></b></span><input type="range" min="50" max="100" data-k="outer"></label>
        </div>`;
      row.querySelectorAll('input[type=range]').forEach(r => {
        r.oninput = () => editProfile(p => { p[prop][r.dataset.k] = +r.value / 100; });
      });
      tbox.appendChild(row);
    }
    $('swapSticks').onchange = e => editProfile(p => { p.swapSticks = e.target.checked; });
  }

  function renderSticks() {
    const p = active();
    const setVal = (el, v) => { if (document.activeElement !== el) el.value = v; };
    document.querySelectorAll('.stick-panel').forEach(sec => {
      const st = p[sec.dataset.stick === 'left' ? 'leftStick' : 'rightStick'] ?? STICK_DEFAULT;
      sec.querySelectorAll('input[type=range]').forEach(r => {
        const v = Math.round(st[r.dataset.k] * 100);
        setVal(r, v);
        const def = SLIDERS.find(x => x[0] === r.dataset.k);
        sec.querySelector(`[data-val="${r.dataset.k}"]`).textContent = def[4](v);
      });
      sec.querySelector('[data-k=invertY]').checked = !!st.invertY;
      sec.querySelectorAll('[data-shape]').forEach(b => b.classList.toggle('active', b.dataset.shape === st.shape));
      const drift = Math.hypot(st.centerX, st.centerY);
      sec.querySelector('[data-v=center]').textContent = drift > 0.001 ? t('Recentrage du drift : {v}', { v: pct(num(drift * 100, 1)) }) : t('Pas de recentrage');
    });
    document.querySelectorAll('.trigger-panel').forEach(row => {
      const trig = p[row.dataset.trigger === 'l2' ? 'l2Trigger' : 'r2Trigger'] ?? TRIGGER_DEFAULT;
      row.querySelectorAll('input[type=range]').forEach(r => {
        const v = Math.round(trig[r.dataset.k] * 100);
        setVal(r, v);
        row.querySelector(`[data-val="${r.dataset.k}"]`).textContent = pct(v);
      });
    });
    $('swapSticks').checked = !!p.swapSticks;
  }

  function drawSticks(main) {
    const p = active();
    const accent = getComputedStyle(document.documentElement).getPropertyValue('--active').trim() || '#fff';
    document.querySelectorAll('.stick-panel').forEach(sec => {
      const left = sec.dataset.stick === 'left';
      const st = p[left ? 'leftStick' : 'rightStick'] ?? STICK_DEFAULT;
      const cv = sec.querySelector('canvas');
      const g = cv.getContext('2d');
      const S = cv.width, c = S / 2, R = S / 2 - 14;
      g.clearRect(0, 0, S, S);
      // zone de course
      g.fillStyle = 'rgba(127,127,127,0.10)';
      g.beginPath(); g.arc(c, c, R, 0, Math.PI * 2); g.fill();
      g.strokeStyle = 'rgba(127,127,127,0.35)'; g.lineWidth = 2;
      g.beginPath(); g.arc(c, c, R * st.outer, 0, Math.PI * 2); g.stroke();
      // zone morte autour du centre recentré
      const cx = c + st.centerX * R, cy = c + st.centerY * R;
      g.fillStyle = 'rgba(248,113,113,0.18)';
      if (st.shape === 'axial') {
        g.fillRect(cx - R * st.inner, c - R, R * st.inner * 2, R * 2);
        g.fillRect(c - R, cy - R * st.inner, R * 2, R * st.inner * 2);
      } else { g.beginPath(); g.arc(cx, cy, Math.max(2, R * st.inner), 0, Math.PI * 2); g.fill(); }
      g.strokeStyle = 'rgba(127,127,127,0.4)'; g.lineWidth = 1;
      g.beginPath(); g.moveTo(c - R, c); g.lineTo(c + R, c); g.moveTo(c, c - R); g.lineTo(c, c + R); g.stroke();
      if (!main) return;

      const rx = left ? main.input.lx : main.input.rx, ry = left ? main.input.ly : main.input.ry;
      const out = main.output;
      // ce qui sort est déjà inversé si les sticks sont échangés : on montre ce que reçoit ce côté
      const ox = out ? (left ? out.lx : out.rx) : 0, oy = out ? (left ? out.ly : out.ry) : 0;
      g.fillStyle = 'rgba(160,166,180,0.9)';
      g.beginPath(); g.arc(c + rx * R, c + ry * R, 7, 0, Math.PI * 2); g.fill();
      g.fillStyle = '#3fd0ff'; g.strokeStyle = accent; g.lineWidth = 2;
      g.beginPath(); g.arc(c + ox * R, c + oy * R, 9, 0, Math.PI * 2); g.fill(); g.stroke();
      sec.querySelector('[data-v=raw]').textContent = `${fmt(rx)}, ${fmt(ry)}`;
      sec.querySelector('[data-v=out]').textContent = `${fmt(ox)}, ${fmt(oy)}`;
    });
    document.querySelectorAll('.trigger-panel').forEach(row => {
      if (!main) return;
      const raw = main.input[row.dataset.trigger] || 0;
      const out = main.output ? main.output[row.dataset.trigger] || 0 : 0;
      row.querySelector('.raw').style.width = (raw * 100).toFixed(1) + '%';
      row.querySelector('.out').style.width = (out * 100).toFixed(1) + '%';
      row.querySelector('[data-v=pct]').textContent = pct(Math.round(out * 100));
    });
  }
  const fmt = v => (v >= 0 ? '+' : '') + (v * 100).toFixed(0);

  function startCalibration(stick, sec) {
    const msg = sec.querySelector('[data-v=cal]');
    msg.hidden = false;
    msg.className = 'cal-msg';
    if (!pads.length) { msg.textContent = t('Branche une manette d\'abord.'); msg.classList.add('err'); return; }
    msg.textContent = t('Lâche complètement le stick… mesure en cours (2,5 s)');
    calibrating[stick] = performance.now() + 2500;
    send({ type: 'calibrate', stick });
  }

  function onCalibrated(r) {
    const sec = document.querySelector(`.stick-panel[data-stick="${r.stick}"]`);
    if (!sec) return;
    delete calibrating[r.stick];
    const msg = sec.querySelector('[data-v=cal]');
    msg.hidden = false;
    msg.className = 'cal-msg ' + (r.ok ? 'ok' : 'err');
    msg.textContent = r.ok
      ? t('Drift mesuré : {drift} · recentré, zone morte réglée à {inner}', { drift: pct(num(r.drift, 1)), inner: pct(r.inner) })
      : r.reason;
  }

  // ---------- jeux associés au profil ----------
  function renderGames() {
    const p = active();
    const box = $('games');
    const key = p.id + p.games.join();
    if (box.dataset.key === key) return;
    box.dataset.key = key;
    box.innerHTML = `<span class="games-label">${t('Jeux')}</span>` +
      p.games.map(g => `<span class="game-chip">${escapeHtml(g)}<button data-game="${escapeHtml(g)}" title="${t('Retirer')}">×</button></span>`).join('') +
      `<button class="link-btn" id="addGame">${t('+ Associer un jeu')}</button>`;
    box.querySelectorAll('[data-game]').forEach(b => {
      b.onclick = () => editProfile(pr => { pr.games = pr.games.filter(g => g !== b.dataset.game); });
    });
    $('addGame').onclick = openApps;
  }

  function openApps() {
    $('appList').innerHTML = `<div class="effect-hint">${t('Recherche des applications ouvertes…')}</div>`;
    $('appInput').value = '';
    $('appsDialog').showModal();
    send({ type: 'listApps' });
  }
  function fillApps(apps) {
    const list = $('appList');
    list.innerHTML = apps.length ? '' : `<div class="effect-hint">${t('Aucune application avec une fenêtre ouverte.')}</div>`;
    for (const a of apps) {
      const b = document.createElement('button');
      b.type = 'button';
      b.className = 'app-item';
      b.innerHTML = `<b>${escapeHtml(a.exe)}</b><span>${escapeHtml(a.title)}</span>`;
      b.onclick = () => {
        list.querySelectorAll('.app-item').forEach(x => x.classList.toggle('active', x === b));
        $('appInput').value = a.exe;
      };
      list.appendChild(b);
    }
  }
  $('appsDialog').addEventListener('close', () => {
    if ($('appsDialog').returnValue !== 'ok') return;
    let exe = $('appInput').value.trim().toLowerCase().split(/[\\/]/).pop();
    if (!exe) return;
    if (!exe.endsWith('.exe')) exe += '.exe';
    const s = getSettings();
    for (const pr of s.profiles) pr.games = pr.games.filter(g => g !== exe); // un jeu = un seul profil
    active().games.push(exe);
    commit();
  });
  $('appInput').addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); $('appsDialog').close('ok'); } });

  buildSticks();

  return {
    /** Disposition changée (autre manette branchée) : les libellés fixes sont reconstruits. */
    rebuild() { buildSticks(); mapKey = ''; },
    /** Après chaque changement de réglages. */
    render() {
      const s = getSettings();
      $('virtualPad').checked = !!s.virtualPad;
      $('hideController').checked = !!s.hideController;
      document.querySelectorAll('#virtualType button').forEach(b => b.classList.toggle('active', b.dataset.vt === s.virtualType));
      renderMapping();
      renderSticks();
      renderGames();
      renderStatus();
    },
    /** À chaque état reçu du cœur (~60 fois par seconde). */
    onState(msg) {
      pads = msg.pads;
      virt = msg.virt ?? virt;
      const main = pads[0];
      renderStatus();
      if (isOn('keys')) {
        document.querySelectorAll('.press-dot').forEach(d => {
          const src = d.dataset.src;
          const v = main ? (src === 'l2' || src === 'r2' ? main.input[src] > 0.5 : main.input[src]) : false;
          d.classList.toggle('on', !!v);
        });
      }
      if (isOn('sticks')) drawSticks(main);
    },
  };
}
