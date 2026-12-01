// Pont avec le cœur C# (WebView2). Hors de l'app (navigateur), un faux cœur permet de travailler l'interface.

const listeners = new Set();
const native = window.chrome?.webview;

export function onMessage(fn) { listeners.add(fn); }
const emit = msg => listeners.forEach(fn => fn(msg));

export function send(msg) {
  if (native) native.postMessage(msg);
  else mock.receive(msg);
}

if (native) native.addEventListener('message', e => emit(e.data));

// ---------- faux cœur (aperçu navigateur uniquement) ----------
const mock = {
  settings: null,
  receive(msg) {
    if (msg.type === 'ready') {
      this.settings ??= {
        activeProfile: 'a', assignments: {}, startWithWindows: false, closeToTray: true, lowBatteryAlert: true, motion: false,
        balanceBrightness: true, background: 'black', backgroundDim: 40, backgroundVersion: 0,
        uiTheme: window.__mockTheme ?? 'system', modelOverrides: {}, previewModel: 'ds4',
        virtualPad: false, virtualType: 'xbox360', hideController: false, hiddenByDriftless: [], cloakBefore: null, hotkeys: {},
        language: 'system', autoUpdate: true,
        profiles: [
          { id: 'a', name: 'Bleu nuit', h: 221, s: 100, b: 100, h2: 330, s2: 100, effect: 'fixed', musicMode: 'pulse', speed: 40, playerLed: -1, ...input() },
          { id: 'b', name: 'Rouge', h: 0, s: 100, b: 100, h2: 330, s2: 100, effect: 'breath', musicMode: 'pulse', speed: 30, playerLed: -1, ...input() },
        ],
      };
      emit({ type: 'settings', settings: this.settings });
      emit({ type: 'wallpaper', version: 1, hasImage: false, color: '#000000' });
      emit({ type: 'update', update: window.__mockUpdate ?? { status: 'uptodate', current: '0.4.0', latest: null, progress: 0, canInstall: true } });
      const tick = () => {
        const p = this.settings.profiles.find(x => x.id === this.settings.activeProfile) ?? this.settings.profiles[0];
        emit({ type: 'state', preview: hsv(p.h, p.s, p.b), pads: window.__mockPads ?? [], virt: window.__mockVirt ?? {
          status: this.settings.virtualPad ? 'ok' : 'off', error: null, count: (window.__mockPads ?? []).length,
          hidhide: { installed: true, busy: false, cloaked: false, hidden: 0, others: 1 }, game: null, gameProfile: null }, actions: window.__mockActions ?? { afk: '', turbo: '', afkMoving: false, turboOn: false, error: null } });
        requestAnimationFrame(tick);
      };
      tick();
    }
    if (msg.type === 'settings') this.settings = msg.settings;
  },
};

function input() {
  const stick = () => ({ inner: 0.06, outer: 0.97, anti: 0, curve: 1, shape: 'radial', centerX: 0, centerY: 0, invertY: false });
  return { mapping: {}, leftStick: stick(), rightStick: stick(), swapSticks: false,
    l2Trigger: { inner: 0.02, outer: 0.98 }, r2Trigger: { inner: 0.02, outer: 0.98 }, games: [],
    antiAfk: { enabled: false, wait: 5, stick: 'left', amplitude: 0.4, speed: 1, light: true },
    turbo: { enabled: false, button: 'cross', interval: 0.25, mode: 'hold', light: true } };
}

function hsv(h, s, v) {
  s /= 100; v /= 100;
  const f = n => { const k = (n + h / 60) % 6; return v - v * s * Math.max(0, Math.min(k, 4 - k, 1)); };
  return [f(5), f(3), f(1)].map(x => Math.round(x * 255));
}
