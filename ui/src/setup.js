// Premier lancement : vérifie que le PC a tout ce qu'il faut (pilotes, logiciels en conflit, manette)
// et propose d'installer ViGEmBus / HidHide en un clic. Réouvrable depuis les réglages.
import { t, pct } from './i18n.js';

// ordre d'affichage : le plus important d'abord
const ROWS = [
  { id: 'vigem', title: 'Manette virtuelle', tag: 'Requis',
    desc: 'ViGEmBus : sans lui, le remap, les zones mortes et les actions n\'arrivent pas aux jeux.' },
  { id: 'hidhide', title: 'Masquage de la vraie manette', tag: 'Recommandé',
    desc: 'HidHide : évite que les jeux voient deux manettes.' },
  { id: 'pad', title: 'Manette', desc: 'Branche-la en USB ou connecte-la en Bluetooth.' },
  { id: 'conflicts', title: 'Logiciels en conflit', desc: 'DS4Windows, DSX ou reWASD bloquent les manettes s\'ils sont ouverts.' },
  { id: 'webview2', title: 'Affichage', desc: 'Microsoft Edge WebView2.' },
];

export function initSetup({ $, send, onMessage, getSettings, commit, getPads, escapeHtml }) {
  let items = null;             // résultat de la vérification (côté Windows)
  const busy = {};              // id -> { phase, progress, error }
  let open = false;

  function show() {
    open = true;
    items = null;
    const el = $('setup');
    el.hidden = false;
    el.classList.remove('closing');
    render(true);
    send({ type: 'setupCheck' });
  }

  function close() {
    const s = getSettings();
    if (s && !s.setupDone) { s.setupDone = true; commit(); }
    const el = $('setup');
    el.classList.add('closing');
    setTimeout(() => { el.hidden = true; el.classList.remove('closing'); open = false; }, 320);
  }

  const item = id => items?.find(i => i.id === id);

  /** État d'une ligne : { status: ok|missing|warn|error|checking|busy, text, action, progress } */
  function rowState(id) {
    const b = busy[id];
    if (b && b.phase !== 'done' && b.phase !== 'error') {
      const text = b.phase === 'download' ? t('Téléchargement… {p}', { p: pct(Math.round(b.progress * 100)) })
        : b.phase === 'verify' ? t('Vérification de la signature…')
        : t('Installation… accepte la demande de Windows');
      return { status: 'busy', text, progress: b.phase === 'download' ? b.progress : 1 };
    }
    if (id === 'pad') {
      const p = getPads()[0];
      return p ? { status: 'ok', text: p.name } : { status: 'checking', text: t('En attente…') };
    }
    const it = item(id);
    if (!it) return { status: 'checking', text: t('Vérification…') };
    const failed = b?.phase === 'error' ? b.error : null;
    switch (id) {
      case 'vigem':
      case 'hidhide': {
        if (it.status === 'ok') return { status: 'ok', text: t('Installé') };
        if (id === 'hidhide' && it.detail === 'reboot') return { status: 'warn', text: t('Redémarre Windows pour terminer') };
        const why = failed === 'cancelled' ? t('Autorisation refusée.')
          : failed === 'unsigned' || failed === 'publisher' ? t('Signature invalide : installation annulée.')
          : failed ? t('L\'installation a échoué.') : null;
        const label = it.detail === 'version' ? t('Mettre à jour') : t('Installer');
        return { status: it.status === 'warn' ? 'warn' : 'missing', text: why ?? (it.detail === 'version' ? t('Version trop ancienne') : t('Absent')),
          action: { label, run: () => install(id) }, page: !!failed };
      }
      case 'conflicts':
        return it.status === 'ok' ? { status: 'ok', text: t('Aucun') }
          : { status: 'warn', text: t('{apps} est ouvert : ferme-le', { apps: it.detail }) };
      case 'webview2':
        return it.status === 'ok' ? { status: 'ok', text: t('Version {v}', { v: (it.detail ?? '').split('.')[0] }) }
          : { status: 'error', text: it.detail ?? '' };
    }
    return { status: 'checking', text: '' };
  }

  function install(id) {
    busy[id] = { phase: 'download', progress: 0 };
    send({ type: 'setupInstall', id });
    render();
  }

  let lastKey = '';
  function render(force = false) {
    if (!open) return;
    const states = ROWS.map(r => [r, rowState(r.id)]);
    const key = JSON.stringify(states.map(([, s]) => [s.status, s.text, s.progress, !!s.action, s.page]));
    if (key === lastKey && !force) return;
    const first = force || !$('setupList').children.length;
    lastKey = key;

    const list = $('setupList');
    if (first) {
      // lignes créées une fois (apparition en cascade), puis seulement mises à jour : pas de clignotement
      list.innerHTML = ROWS.map((r, i) => `
        <div class="setup-row" data-id="${r.id}" style="--i:${i}">
          <i class="setup-ico"></i>
          <div class="setup-text"><b>${t(r.title)}${r.tag ? ` <span class="tag">${t(r.tag)}</span>` : ''}</b><small>${t(r.desc)}</small></div>
          <div class="setup-act"></div>
          <div class="setup-bar"><i></i></div>
        </div>`).join('');
    }
    for (const [r, s] of states) {
      const row = list.querySelector(`[data-id="${r.id}"]`);
      row.dataset.status = s.status;
      const act = row.querySelector('.setup-act');
      act.innerHTML = `<span class="setup-state">${escapeHtml(s.text ?? '')}</span>`
        + (s.action ? `<button class="btn-ghost setup-btn">${escapeHtml(s.action.label)}</button>` : '')
        + (s.page ? `<button class="link-btn setup-page">${t('Page de téléchargement')}</button>` : '');
      act.querySelector('.setup-btn')?.addEventListener('click', s.action?.run);
      act.querySelector('.setup-page')?.addEventListener('click', () => send({ type: 'setupPage', id: r.id }));
      row.querySelector('.setup-bar i').style.width = s.status === 'busy' ? `${Math.round((s.progress ?? 0) * 100)}%` : '0';
    }

    // le bouton principal dit clairement ce qui se passe si le pilote indispensable manque
    const ready = item('vigem')?.status === 'ok';
    const go = $('setupContinue');
    go.textContent = items && !ready ? t('Continuer sans') : t('C\'est parti');
    go.className = items && !ready ? 'btn-ghost setup-go' : 'btn-primary setup-go';
    $('setupNote').textContent = items && !ready
      ? t('Sans ViGEmBus, Driftless gère la lumière et le drift à l\'écran, mais rien n\'arrive aux jeux.')
      : t('Tu pourras revenir ici depuis les réglages.');
  }

  onMessage(msg => {
    if (msg.type === 'setup') { items = msg.items; render(); }
    if (msg.type === 'setupProgress') { busy[msg.id] = msg; render(); }
  });
  $('setupContinue').onclick = close;
  $('setupRecheck').onclick = () => { items = null; render(); send({ type: 'setupCheck' }); };
  $('openSetup').onclick = show;
  // retour sur la fenêtre (après une installation, un logiciel fermé…) : on revérifie
  window.addEventListener('focus', () => { if (open && !Object.values(busy).some(b => b.phase !== 'done' && b.phase !== 'error')) send({ type: 'setupCheck' }); });

  return {
    /** Réglages reçus : premier lancement -> l'écran s'ouvre. */
    onSettings(s) { if (!s.setupDone && !open && !shownOnce) { shownOnce = true; show(); } },
    /** Manettes branchées : la ligne « Manette » suit en direct. */
    onState() { render(); },
  };
}
let shownOnce = false;
