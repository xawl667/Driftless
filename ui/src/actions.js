import { plain, familyLabel } from './glyphs.js';
import { t, num, pct } from './i18n.js';

// Phase 3 : actions automatiques natives (anti-inactivité, auto-clic) + vérification réelle.

const BUTTONS = [
  ['cross', 'Croix'], ['circle', 'Rond'], ['square', 'Carré'], ['triangle', 'Triangle'],
  ['l1', 'L1'], ['r1', 'R1'], ['l2', 'L2'], ['r2', 'R2'], ['l3', 'L3'], ['r3', 'R3'],
  ['up', 'Haut'], ['down', 'Bas'], ['left', 'Gauche'], ['right', 'Droite'],
  ['share', 'Share / Create'], ['options', 'Options'], ['ps', 'PS'], ['touchpad', 'Pavé tactile'],
  ['l4', 'L4'], ['r4', 'R4'],
];
const sec = v => num(v, 2);

export function initActions({ $, getSettings, active, commit, editProfile, send, onMessage }) {
  let pads = [], virt = null, status = null;

  // ---------- réglages ----------
  // touches proposées : celles de la manette branchée (sinon celles d'une manette PlayStation), avec ses noms
  let optionsKey = '';
  function fillTurboButtons() {
    const avail = pads[0]?.sources;
    const list = BUTTONS.filter(([v]) => avail ? avail.includes(v) : !['l4', 'r4'].includes(v));
    const key = list.map(b => b[0]).join() + familyLabel('cross', '');
    if (key === optionsKey) return;
    optionsKey = key;
    $('turboButton').innerHTML = list.map(([v, l]) => `<option value="${v}">${plain(v, t(familyLabel(v, l)).split(' · ')[0])}</option>`).join('');
  }
  fillTurboButtons();

  // ---------- choisir la touche en appuyant dessus ----------
  let learning = null; // { until, ignore: Set des touches déjà enfoncées au départ }
  $('turboLearn').onclick = () => {
    const main = pads[0];
    if (!main) { flash(t('Branche une manette pour choisir la touche en appuyant dessus.')); return; }
    learning = { until: performance.now() + 8000, ignore: new Set(BUTTONS.map(b => b[0]).filter(n => isDown(main.input, n))) };
    $('turboLearn').textContent = t('Appuie sur une touche de la manette…');
    $('turboLearn').classList.add('listening');
  };
  const isDown = (inp, n) => (n === 'l2' || n === 'r2') ? (inp[n] || 0) > 0.5 : !!inp[n];
  function learn(main) {
    if (!learning) return;
    if (performance.now() > learning.until || !main) { stopLearning(); return; }
    for (const [n] of BUTTONS) {
      if (!isDown(main.input, n)) { learning.ignore.delete(n); continue; }
      if (learning.ignore.has(n)) continue;
      editProfile(p => { p.turbo.button = n; });
      stopLearning();
      return;
    }
  }
  function stopLearning() {
    learning = null;
    $('turboLearn').textContent = t('Choisir en appuyant sur la manette');
    $('turboLearn').classList.remove('listening');
  }

  // ---------- raccourcis clavier ----------
  const KEYMAP = { Space: 'Space', Enter: 'Enter', Tab: 'Tab', Insert: 'Insert', Delete: 'Delete', Home: 'Home', End: 'End',
    PageUp: 'PageUp', PageDown: 'PageDown', ArrowUp: 'Up', ArrowDown: 'Down', ArrowLeft: 'Left', ArrowRight: 'Right',
    Backquote: 'Oemtilde', Minus: 'OemMinus', Equal: 'Oemplus', Pause: 'Pause' };
  function keyName(code) {
    if (/^Key[A-Z]$/.test(code)) return code.slice(3);
    if (/^Digit\d$/.test(code)) return 'D' + code.slice(5);
    if (/^Numpad\d$/.test(code)) return 'NumPad' + code.slice(6);
    if (/^F([1-9]|1\d|2[0-4])$/.test(code)) return code;
    return KEYMAP[code] ?? null;
  }
  const pretty = combo => combo ? combo.split('+').map(k => k.replace(/^D(\d)$/, '$1').replace(/^NumPad/, t('Pavé num. '))).join(' + ') : t('Aucun');
  let recording = null;
  document.querySelectorAll('.hotkey-btn').forEach(b => {
    b.onclick = () => {
      recording = b.dataset.action;
      send({ type: 'hotkeysPause', on: true });
      document.querySelectorAll('.hotkey-btn').forEach(x => x.classList.toggle('listening', x === b));
      b.textContent = t('Appuie sur la combinaison… (Échap pour annuler)');
    };
  });
  document.querySelectorAll('[data-clear]').forEach(b => {
    b.onclick = () => { delete getSettings().hotkeys[b.dataset.clear]; commit(); };
  });
  // fenêtre quittée pendant la saisie : on annule et on rend les raccourcis
  window.addEventListener('blur', () => {
    if (!recording) return;
    recording = null;
    send({ type: 'hotkeysPause', on: false });
    document.querySelectorAll('.hotkey-btn').forEach(x => x.classList.remove('listening'));
    render();
  });
  window.addEventListener('keydown', e => {
    if (!recording) return;
    e.preventDefault(); e.stopPropagation();
    if (['Control', 'Alt', 'Shift', 'Meta'].includes(e.key)) return; // on attend la touche principale
    const action = recording;
    recording = null;
    send({ type: 'hotkeysPause', on: false });
    document.querySelectorAll('.hotkey-btn').forEach(x => x.classList.remove('listening'));
    if (e.key === 'Escape') { render(); return; }
    const key = keyName(e.code);
    const mods = [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win'].filter(Boolean);
    if (!key) { flash(t('Cette touche ne peut pas servir de raccourci : essaie une lettre, un chiffre ou F1 à F24.')); render(); return; }
    if (!mods.length && !/^F\d+$/.test(key)) { flash(t('Ajoute Ctrl, Alt ou Maj (une lettre seule gênerait ta frappe), ou utilise une touche F1 à F24.')); render(); return; }
    const combo = [...mods, key].join('+');
    const s = getSettings();
    for (const [a, c] of Object.entries(s.hotkeys)) if (c === combo && a !== action) delete s.hotkeys[a]; // un raccourci = une action
    s.hotkeys[action] = combo;
    commit();
  }, true);

  // activer une action active aussi le remap : sans manette virtuelle, rien n'atteint le jeu
  function enable(kind, on) {
    editProfile(p => { p[kind].enabled = on; });
    const s = getSettings();
    if (on && !s.virtualPad) { s.virtualPad = true; commit(); flash(t('Remap activé automatiquement : il est nécessaire pour envoyer les actions au jeu.')); }
  }
  $('afkEnabled').onchange = e => enable('antiAfk', e.target.checked);
  $('turboEnabled').onchange = e => enable('turbo', e.target.checked);

  const range = (id, set) => { $(id).oninput = e => editProfile(p => set(p, +e.target.value)); };
  range('afkWait', (p, v) => { p.antiAfk.wait = v; });
  range('afkAmplitude', (p, v) => { p.antiAfk.amplitude = v / 100; });
  range('afkSpeed', (p, v) => { p.antiAfk.speed = v / 10; });
  range('turboInterval', (p, v) => { p.turbo.interval = v / 100; });
  $('afkLight').onchange = e => editProfile(p => { p.antiAfk.light = e.target.checked; });
  $('turboLight').onchange = e => editProfile(p => { p.turbo.light = e.target.checked; });
  $('turboButton').onchange = e => editProfile(p => { p.turbo.button = e.target.value; });
  document.querySelectorAll('#afkStick button').forEach(b => { b.onclick = () => editProfile(p => { p.antiAfk.stick = b.dataset.v; }); });
  document.querySelectorAll('#turboMode button').forEach(b => { b.onclick = () => editProfile(p => { p.turbo.mode = b.dataset.v; }); });

  // ---------- « prêt à fonctionner » ----------
  $('fixRemap').onclick = () => { getSettings().virtualPad = true; commit(); };
  $('fixHide').onclick = () => { const s = getSettings(); s.virtualPad = true; s.hideController = true; commit(); };

  function check(id, ok, text, fixId) {
    const li = $(id);
    li.className = ok === true ? 'ok' : ok === false ? 'bad' : 'warn';
    li.querySelector('span').textContent = text;
    if (fixId) $(fixId).hidden = ok === true;
  }

  function renderChecks() {
    const s = getSettings();
    if (!s || !virt) return;
    check('chkPad', pads.length > 0, pads.length > 0 ? t('Manette branchée') : t('Aucune manette branchée'));
    check('chkRemap', !!s.virtualPad, s.virtualPad ? t('Remap activé : les actions passent par la manette virtuelle') : t('Remap désactivé : les actions ne peuvent pas atteindre le jeu'), 'fixRemap');
    const h = virt.hidhide;
    if (!h.installed) {
      check('chkHide', null, t('HidHide n\'est pas installé : si le jeu écoute ta vraie manette, il ignorera les actions'));
      $('fixHide').hidden = true;
    } else {
      const hidden = h.hidden > 0 && h.cloaked;
      check('chkHide', hidden ? true : null, hidden ? t('Vraie manette cachée aux jeux : le jeu n\'écoute que la manette virtuelle')
        : t('Vraie manette visible : selon le jeu, il peut l\'écouter et ignorer les actions'), 'fixHide');
    }
  }

  // ---------- auto-test réel ----------
  $('selfTestBtn').onclick = () => {
    $('selfTestBtn').disabled = true;
    $('selfTestOut').hidden = false;
    $('selfTestOut').innerHTML = `<div class="st-line">${t('Test en cours (environ 10 s) : une manette virtuelle temporaire est créée…')}</div>`;
    send({ type: 'selfTest' });
  };
  onMessage(msg => {
    if (msg.type === 'selfTestProgress') {
      $('selfTestOut').insertAdjacentHTML('beforeend', `<div class="st-line">… ${escape(msg.text)}</div>`);
    }
    if (msg.type === 'selfTest') {
      $('selfTestBtn').disabled = false;
      const ok = msg.lines.every(l => l.ok);
      $('selfTestOut').innerHTML = msg.lines.map(l => `<div class="st-line ${l.ok ? 'ok' : 'bad'}">${l.ok ? '✓' : '✗'} ${escape(l.text)}</div>`).join('')
        + `<div class="st-result ${ok ? 'ok' : 'bad'}">${ok ? t('Tout fonctionne : ce que tu vois ici, c\'est ce que Windows transmet réellement aux jeux.') : t('Un problème a été détecté (détails ci-dessus).')}</div>`;
    }
  });
  const escape = s => s.replace(/[&<>]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' }[c]));

  let flashTimer = null;
  function flash(text) {
    const el = $('actionsNote');
    el.textContent = text; el.hidden = false;
    clearTimeout(flashTimer);
    flashTimer = setTimeout(() => { el.hidden = true; }, 6000);
  }

  // ---------- rendu ----------
  function render() {
    const p = active();
    if (!p?.antiAfk || !p?.turbo) return;
    const a = p.antiAfk, tb = p.turbo;
    const setVal = (id, v) => { const el = $(id); if (document.activeElement !== el) el.value = v; };
    $('afkEnabled').checked = !!a.enabled;
    $('afkCard').classList.toggle('on', !!a.enabled);
    setVal('afkWait', a.wait); $('afkWaitVal').textContent = sec(a.wait) + ' s';
    setVal('afkAmplitude', Math.round(a.amplitude * 100)); $('afkAmplitudeVal').textContent = pct(Math.round(a.amplitude * 100));
    setVal('afkSpeed', Math.round(a.speed * 10)); $('afkSpeedVal').textContent = t('{n} tour/s', { n: sec(a.speed) });
    $('afkLight').checked = !!a.light;
    document.querySelectorAll('#afkStick button').forEach(b => b.classList.toggle('active', b.dataset.v === a.stick));

    fillTurboButtons();
    $('turboEnabled').checked = !!tb.enabled;
    $('turboCard').classList.toggle('on', !!tb.enabled);
    if (document.activeElement !== $('turboButton')) $('turboButton').value = tb.button;
    setVal('turboInterval', Math.round(tb.interval * 100)); $('turboIntervalVal').textContent = sec(tb.interval) + ' s';
    $('turboLight').checked = !!tb.light;
    for (const b of document.querySelectorAll('.hotkey-btn')) {
      if (b !== document.querySelector('.hotkey-btn.listening')) b.textContent = pretty(getSettings().hotkeys?.[b.dataset.action]);
    }
    document.querySelectorAll('[data-clear]').forEach(b => { b.hidden = !getSettings().hotkeys?.[b.dataset.clear]; });
    document.querySelectorAll('#turboMode button').forEach(b => b.classList.toggle('active', b.dataset.v === tb.mode));
    renderLive();
    renderChecks();
  }

  function renderLive() {
    const p = active();
    if (!p?.antiAfk) return;
    const live = (id, on, text, hot) => {
      const el = $(id);
      el.hidden = !on;
      if (on) { el.textContent = text || t('En attente d\'une manette branchée'); el.className = 'action-live' + (hot ? ' hot' : ''); }
    };
    live('afkStatus', p.antiAfk.enabled, status?.afk, status?.afkMoving);
    live('turboStatus', p.turbo.enabled, status?.turbo, status?.turboOn);
    for (const a of ['antiAfk', 'turbo']) {
      const el = $(a + 'HotkeyError');
      const failed = status?.hotkeyFailed?.[a];
      el.hidden = !failed;
      el.textContent = failed ? t('{combo} est déjà utilisé par une autre application : choisis une autre combinaison.', { combo: pretty(failed) }) : '';
    }
    $('actionsError').hidden = !status?.error;
    $('actionsError').textContent = status?.error ? t('Erreur interne : {e} (détails dans driftless.log)', { e: status.error }) : '';
  }

  return {
    render,
    onState(msg) {
      pads = msg.pads;
      virt = msg.virt ?? virt;
      status = msg.actions ?? status;
      learn(msg.pads[0]);
      renderLive();
      renderChecks();
    },
  };
}
