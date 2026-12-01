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
// ?pad=dualsense|ds4|8bitdo  ?tab=keys  ?theme=light  ?lang=en : pour travailler chaque écran
const query = new URLSearchParams(location.search);
const MOCK_PADS = {
  dualsense: { kind: 'dualsense', model: 'dualsense', name: 'DualSense', family: 'playstation', connection: 'bluetooth', battery: 72,
    caps: { light: true, playerLeds: true, rumble: true, battery: true, touchpad: true, motion: true } },
  ds4: { kind: 'ds4', model: 'ds4', name: 'DualShock 4', family: 'playstation', connection: 'usb', battery: 100,
    caps: { light: true, playerLeds: false, rumble: true, battery: true, touchpad: true, motion: true } },
  '8bitdo': { kind: '8bitdo-u2c', model: 'generic', name: '8BitDo Ultimate 2C', family: 'xbox', connection: 'usb', battery: null,
    caps: { light: false, playerLeds: false, rumble: false, battery: false, touchpad: false, motion: false },
    sources: ['cross', 'circle', 'square', 'triangle', 'up', 'down', 'left', 'right', 'l1', 'r1', 'l2', 'r2', 'l3', 'r3', 'share', 'options', 'ps', 'l4', 'r4'] },
};
function mockPad(name) {
  const m = MOCK_PADS[name];
  if (!m) return null;
  const sony = ['cross', 'circle', 'square', 'triangle', 'up', 'down', 'left', 'right', 'l1', 'r1', 'l2', 'r2', 'l3', 'r3', 'share', 'options', 'ps', 'touchpad', 'mic'];
  return { id: 'mock-' + name, key: 'mock-' + name, kind: m.kind, model: m.model, name: m.name, family: m.family, caps: m.caps,
    sources: m.sources ?? (m.kind === 'ds4' ? sony.filter(s => s !== 'mic') : sony), connection: m.connection, output: null, slot: 0, profile: 'a',
    color: null, input: { lx: 0, ly: 0, rx: 0, ry: 0, l2: 0, r2: 0, buttons: [], battery: m.battery, charging: false } };
}
const SUPPORTED = [
  { name: 'DualSense', detail: 'PS5, et DualSense Edge', family: 'playstation', connections: ['usb', 'bluetooth'], features: ['light', 'playerLeds', 'rumble', 'battery', 'touchpad'] },
  { name: 'DualShock 4', detail: 'PS4, v1 et v2, adaptateur sans fil Sony', family: 'playstation', connections: ['usb', 'bluetooth', 'wireless'], features: ['light', 'rumble', 'battery', 'touchpad'] },
  { name: 'Manettes Xbox', detail: 'Series X|S, One, Elite, 360', family: 'xbox', connections: ['usb', 'bluetooth', 'wireless'], features: ['rumble', 'battery'] },
  { name: '8BitDo Ultimate 2C', detail: 'Filaire, mode D-input (B)', family: 'xbox', connections: ['usb'], features: ['paddles'] },
  { name: 'Manette Switch Pro', detail: 'Aussi les 8BitDo en mode Switch', family: 'nintendo', connections: ['usb', 'bluetooth'], features: ['battery'], experimental: true },
];

const mock = {
  settings: null,
  receive(msg) {
    if (msg.type === 'ready') {
      this.settings ??= {
        activeProfile: 'a', assignments: {}, startWithWindows: false, closeToTray: true, lowBatteryAlert: true, motion: false,
        balanceBrightness: true, background: 'black', backgroundDim: 40, backgroundVersion: 0,
        uiTheme: window.__mockTheme ?? query.get('theme') ?? 'system', modelOverrides: {}, previewModel: 'ds4',
        virtualPad: false, virtualType: 'xbox360', hideController: false, hiddenByDriftless: [], cloakBefore: null, hotkeys: {},
        language: 'system', autoUpdate: true,
        profiles: [
          { id: 'a', name: 'Bleu nuit', h: 221, s: 100, b: 100, h2: 330, s2: 100, effect: 'fixed', musicMode: 'pulse', speed: 40, playerLed: -1, ...input() },
          { id: 'b', name: 'Rouge', h: 0, s: 100, b: 100, h2: 330, s2: 100, effect: 'breath', musicMode: 'pulse', speed: 30, playerLed: -1, ...input() },
        ],
      };
      emit({ type: 'supported', pads: SUPPORTED });
      emit({ type: 'settings', settings: this.settings });
      emit({ type: 'wallpaper', version: 1, hasImage: false, color: '#000000' });
      const qp = (query.get('pad') ?? '').split(',').map(mockPad).filter(Boolean).map((p, i) => ({ ...p, slot: i }));
      if (qp.length && !window.__mockPads) window.__mockPads = qp;
      if (query.has('rename')) setTimeout(() => document.getElementById('renameProfile')?.click(), 500);
      // capture sans écran (navigateur sans affichage) : les transitions y restent figées
      if (query.has('shot')) document.head.insertAdjacentHTML('beforeend', '<style>*{transition:none!important;animation:none!important}</style>');
      if (query.has('menu')) setTimeout(() => document.getElementById('profileBtn')?.click(), 400);
      const tab = query.get('tab');
      if (tab) setTimeout(() => tab === 'settings' ? window.__openSettings?.() : document.querySelector(`#tabs [data-tab="${tab}"]`)?.click(), 300);
      emit({ type: 'update', update: window.__mockUpdate ?? { status: 'uptodate', current: '0.4.0', latest: null, progress: 0, canInstall: true } });
      const tick = () => {
        const p = this.settings.profiles.find(x => x.id === this.settings.activeProfile) ?? this.settings.profiles[0];
        const color = hsv(p.h, p.s, p.b);
        const mockPads = (window.__mockPads ?? []).map(x => ({ ...x, color: x.color ?? (x.caps?.light === false ? [0, 0, 0] : color) }));
        emit({ type: 'state', preview: color, pads: mockPads, virt: window.__mockVirt ?? {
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
