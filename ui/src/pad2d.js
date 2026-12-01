// Vue 2D de face façon « input overlay » : la manette reste fixe, chaque entrée se lit d'un coup d'œil.
// Visuels : Gamepad Asset Pack par AL2009man (MIT) — https://github.com/AL2009man/Gamepad-Asset-Pack

const SVG_NS = 'http://www.w3.org/2000/svg';
const INK_NS = 'http://www.inkscape.org/namespaces/inkscape';

/** Nom du calque Inkscape -> commande. Les libellés diffèrent selon le fichier (fautes comprises). */
const LAYOUTS = {
  ds4: {
    file: 'pads/ds4.svg',
    buttons: {
      up: 'D-PAD Up', right: 'D-PAD Right', down: 'D-PAD Down', left: 'D-PAD Left',
      triangle: 'Triangle', square: 'Square', circle: 'Circle', cross: 'Cross',
      share: 'Share Button', options: 'Option Button', ps: 'PS Button',
      l1: 'L1', r1: 'R1', touchpad: 'Touchpad',
    },
    sticks: { l: 'Left Stick', r: 'Right Stick' },
    triggers: { l2: 'Left Trigger', r2: 'Right Trigger' },
    lights: ['Front Lightbar', 'Rear Lightbar'],
    touchpad: 'Touchpad',
    body: 'Controller Body',
    offColor: '#1d1f24',
  },
  dualsense: {
    file: 'pads/dualsense.svg',
    buttons: {
      up: 'D-PAD Up', right: 'D-PAD Right', down: 'D-PAD Down', left: 'D-PAD Left',
      triangle: 'Triangle', square: 'Square', circle: 'Circle', cross: 'Crosss',
      share: 'Create Button', options: 'Option Button', mic: 'Mute',
      l1: 'L1', r1: 'R1',
    },
    sticks: { l: 'Left Stick', r: 'Right Stick' },
    triggers: { l2: 'L2 Triggers', r2: 'R2 Trigger' },
    lights: ['LED'],          // les deux bandes le long du pavé tactile
    lightParent: 'Controlelr Body V2',
    touchFromLights: true,    // pas de calque « pavé tactile » : la zone est entre les deux bandes lumineuses
    body: 'Controlelr Body V2',
    offColor: '#c9ced8',
  },
  // manette générique disposition Xbox avec L4 / R4 (8BitDo…) : dessin original de Driftless
  generic: {
    file: 'pads/generic.svg',
    buttons: {
      up: 'D-PAD Up', right: 'D-PAD Right', down: 'D-PAD Down', left: 'D-PAD Left',
      triangle: 'Y', square: 'X', circle: 'B', cross: 'A',
      share: 'View', options: 'Menu', ps: 'Home',
      l1: 'LB', r1: 'RB', l4: 'L4', r4: 'R4',
    },
    sticks: { l: 'Left Stick', r: 'Right Stick' },
    triggers: { l2: 'LT', r2: 'RT' },
    lights: [],
    body: 'Body',
    offColor: '#1d1f24',
  },
};
// Xbox Series / One / Elite (et manettes XInput inconnues)
LAYOUTS.xbox = {
  file: 'pads/xboxseries.svg',
  buttons: {
    triangle: 'Y Button', square: 'X Button', circle: 'B Button', cross: 'A Button',
    share: 'View Button', options: 'Menu Button', ps: 'Xbox Guide Button',
  },
  halves: [{ group: 'Bumpers', names: ['l1', 'r1'] }],  // LB et RB : une seule forme pour les deux
  dpad: 'Main D-PAD',                                     // croix d'une seule pièce : branches ajoutées
  sticks: { l: 'Left Stick', r: 'Right Stick' },
  triggers: { l2: 'Left Trigger', r2: 'Right Trigger' },
  lights: [],
};
// Xbox 360 et compatibles (identité 045E:028E des manettes tierces en mode X)
LAYOUTS.xbox360 = {
  file: 'pads/xbox360.svg',
  buttons: {
    triangle: 'Y Button', square: 'X Button', circle: 'B Button', cross: 'A Button',
    share: 'Back Button', options: 'Start Button', ps: 'Xbox Button',
    l1: 'Left Bumper', r1: 'Right Bumper',
  },
  dpad: 'Regular D-PAD',
  sticks: { l: 'Left Stick', r: 'Right Stick' },
  triggers: { l2: 'Left Trigger', r2: 'Right Trigger' },
  lights: [],
};
// Switch Pro : noms positionnels (cross = bouton du bas = B chez Nintendo)
LAYOUTS.nintendo = {
  file: 'pads/switchpro.svg',
  buttons: {
    triangle: 'X Button', square: 'Y Button', circle: 'A Button', cross: 'B Button',
    share: 'Minus', options: 'Plus', ps: 'Home', touchpad: 'Capture',
    l1: 'L Bumper', r1: 'R Bumper',
  },
  dpad: 'D-PAD',
  sticks: { l: 'Left Joystick', r: 'Right Joystick' },
  triggers: { l2: 'ZL Trigger', r2: 'ZR Trigger' },
  lights: [],
};

const HIGHLIGHT = '#3fd0ff';
const AUTO = '#ff9a2e';   // ce qu'un script envoie au jeu

export function createPadView(container) {
  const cache = {};
  let view = null;          // vue active
  let wanted = null;
  let color = [0, 0, 0];

  async function load(kind) {
    const layout = LAYOUTS[kind] ?? LAYOUTS.ds4;
    if (!cache[layout.file]) {
      cache[layout.file] = fetch(layout.file).then(r => r.text()).then(text => {
        const doc = new DOMParser().parseFromString(text, 'image/svg+xml');
        return doc.documentElement;
      });
    }
    const source = await cache[layout.file];
    return build(source.cloneNode(true), layout);
  }

  async function setModel(kind) {
    if (kind === wanted) return;
    wanted = kind;
    const next = await load(kind);
    if (wanted !== kind) return;
    // autre manette : l'ancienne s'efface, la nouvelle apparaît (pas de saut brutal)
    const old = container.firstElementChild;
    const motion = !document.documentElement.classList.contains('reduce-motion');
    if (old && motion) {
      await container.animate([{ opacity: 1 }, { opacity: 0, transform: 'scale(0.985)' }],
        { duration: 140, easing: 'ease-in' }).finished.catch(() => {});
      if (wanted !== kind) return;
    }
    container.replaceChildren(next.svg);
    view = next;
    applyColor();
    if (old && motion)
      container.animate([{ opacity: 0, transform: 'scale(0.985)' }, { opacity: 1, transform: 'none' }],
        { duration: 340, easing: 'cubic-bezier(0.2, 0.7, 0.2, 1)' });
  }

  function applyColor() {
    if (!view) return;
    const lum = Math.max(...color) / 255;
    const full = lum > 0 ? color.map(c => Math.round(c / lum)) : [0, 0, 0];
    for (const lit of view.lights) {
      lit.style.opacity = lum.toFixed(3);   // intensité : 0 = éteint, proportionnel au curseur
      for (const p of lit.querySelectorAll('path, rect, ellipse, circle, polygon')) p.style.fill = `rgb(${full.join(',')})`;
    }
  }

  return {
    setModel,
    setColor(rgb) {
      if (rgb[0] === color[0] && rgb[1] === color[1] && rgb[2] === color[2]) return;
      color = rgb.slice();
      applyColor();
    },
    /**
     * Ce que reçoit réellement le jeu (après remap et scripts), en orange quand ça diffère de tes doigts :
     * touche pressée par un script, touche coupée (turbo), stick bougé par un script.
     */
    setOutput(out, input, show) {
      if (!view) return;
      for (const [name, g] of Object.entries(view.buttons)) {
        const phys = !!input?.[name];
        const game = !!out?.buttons?.includes(name);
        g.classList.toggle('auto', !!show && game && !phys);
        g.classList.toggle('cut', !!show && phys && !game);
      }
      for (const side of ['l', 'r']) {
        const st = view.sticks[side];
        if (!st) continue;
        const ox = out ? out[side + 'x'] : 0, oy = out ? out[side + 'y'] : 0;
        const ix = input?.[side + 'x'] || 0, iy = input?.[side + 'y'] || 0;
        const phys3 = !!input?.[side + '3'], game3 = !!out?.buttons?.includes(side + '3');
        st.group.classList.toggle('auto', !!show && game3 && !phys3);
        st.group.classList.toggle('cut', !!show && phys3 && !game3);
        const differs = !!show && out && Math.hypot(ox - ix, oy - iy) > 0.08 && Math.hypot(ox, oy) > 0.05;
        st.out.style.display = differs ? '' : 'none';
        if (differs) st.out.setAttribute('transform', `translate(${(ox * st.travel).toFixed(2)} ${(oy * st.travel).toFixed(2)})`);
      }
    },
    setInput(s) {
      if (!view) return;
      s = s || {};
      for (const [name, g] of Object.entries(view.buttons)) g.classList.toggle('lit', !!s[name]);
      for (const side of ['l', 'r']) {
        const st = view.sticks[side];
        if (!st) continue;
        const x = s[side + 'x'] || 0, y = s[side + 'y'] || 0;
        st.marker.setAttribute('transform', `translate(${(x * st.travel).toFixed(2)} ${(y * st.travel).toFixed(2)})`);
        st.group.classList.toggle('lit', !!s[side + '3']);
        st.marker.classList.toggle('moving', Math.hypot(x, y) > 0.12);
      }
      for (const name of ['l2', 'r2']) {
        const tr = view.triggers[name];
        if (!tr) continue;
        const v = Math.max(0, Math.min(1, s[name] || 0));
        tr.rect.setAttribute('height', (tr.box.height * v).toFixed(2));
        tr.label.textContent = v > 0.02 ? Math.round(v * 100) + ' %' : '';
      }
      if (view.touch) {
        view.touch.dot.style.display = s.touch ? '' : 'none';
        if (s.touch) {
          const b = view.touch.box;
          view.touch.dot.setAttribute('cx', (b.x + s.touch[0] * b.width).toFixed(1));
          view.touch.dot.setAttribute('cy', (b.y + s.touch[1] * b.height).toFixed(1));
        }
      }
    },
  };
}

/** Prépare un SVG : repère les calques, ajoute repères de sticks, jauges et voyant. */
function build(svg, layout) {
  // nettoyage : métadonnées d'éditeur et taille fixe
  svg.querySelectorAll('metadata').forEach(n => n.remove());
  for (const n of [...svg.children]) if (n.localName === 'namedview') n.remove();
  svg.removeAttribute('width');
  svg.removeAttribute('height');
  svg.removeAttribute('inkscape:export-filename');
  svg.setAttribute('preserveAspectRatio', 'xMidYMid meet');
  svg.classList.add('pad-svg');

  const label = g => (g.getAttributeNS(INK_NS, 'label') ?? g.getAttribute('inkscape:label') ?? '').trim();
  // calques, mais aussi formes nommées (ZL / ZR, L / R de la Switch Pro sont de simples tracés)
  const groups = [...svg.querySelectorAll('g, path, rect, circle, ellipse, polygon')];
  const find = (name, within) => groups.find(g => label(g) === name && (!within || within.contains(g)));

  // le SVG doit être dans le document pour mesurer les calques
  const probe = document.createElement('div');
  probe.style.cssText = 'position:fixed;left:-10000px;top:0;width:1600px;height:900px;visibility:hidden';
  probe.appendChild(svg);
  document.body.appendChild(probe);
  const bbox = g => g.getBBox();          // dans le repère propre du calque
  // calque frère qui partage la transformation du calque mesuré : ses coordonnées = celles de getBBox()
  const overlayFor = (g, cls) => {
    const o = document.createElementNS(SVG_NS, 'g');
    if (g.getAttribute('transform')) o.setAttribute('transform', g.getAttribute('transform'));
    o.setAttribute('class', cls);
    g.parentNode.insertBefore(o, g.nextSibling);
    return o;
  };

  const defs = svg.querySelector('defs') ?? svg.insertBefore(document.createElementNS(SVG_NS, 'defs'), svg.firstChild);
  const uid = Math.random().toString(36).slice(2, 7);
  const vb = svg.viewBox.baseVal;
  const unit = vb.width / 1000;           // taille relative au dessin

  // filtre « touche allumée » : la touche prend la couleur de surbrillance en gardant un peu de son dessin
  defs.insertAdjacentHTML('beforeend', `
    <filter id="lit-${uid}" x="-5%" y="-5%" width="110%" height="110%">
      <feFlood flood-color="${HIGHLIGHT}" result="c"/>
      <feComposite in="c" in2="SourceAlpha" operator="in" result="tint"/>
      <feComposite in="SourceGraphic" in2="tint" operator="arithmetic" k1="0" k2="0.22" k3="0.85" k4="0"/>
    </filter>
    <filter id="auto-${uid}" x="-5%" y="-5%" width="110%" height="110%">
      <feFlood flood-color="${AUTO}" result="c"/>
      <feComposite in="c" in2="SourceAlpha" operator="in" result="tint"/>
      <feComposite in="SourceGraphic" in2="tint" operator="arithmetic" k1="0" k2="0.22" k3="0.85" k4="0"/>
    </filter>
    <filter id="led-${uid}" x="0" y="0" width="100%" height="100%">
      <feGaussianBlur in="SourceGraphic" stdDeviation="${(2.2 * unit).toFixed(2)}" result="soft"/>
      <feComposite in="soft" in2="SourceAlpha" operator="in"/>
    </filter>`);
  svg.style.setProperty('--lit-filter', `url(#lit-${uid})`);
  svg.style.setProperty('--auto-filter', `url(#auto-${uid})`);

  const view = { svg, buttons: {}, sticks: {}, triggers: {}, lights: [], touch: null };

  for (const [name, lab] of Object.entries(layout.buttons)) {
    if (!lab) continue;
    const g = find(lab);
    if (g) { g.classList.add('btn'); view.buttons[name] = g; }
  }

  // deux boutons dessinés d'une seule forme (LB + RB) : chaque moitié s'allume seule, le centre jamais
  for (const { group, names } of layout.halves ?? []) {
    const g = find(group);
    if (!g) continue;
    const b = bbox(g);
    names.forEach((n, i) => {
      const clipId = `half-${n}-${uid}`;
      const x = i === 0 ? b.x : b.x + b.width * 0.58;
      defs.insertAdjacentHTML('beforeend',
        `<clipPath id="${clipId}"><rect x="${x}" y="${b.y - 1}" width="${b.width * 0.42}" height="${b.height + 2}"/></clipPath>`);
      const half = g.cloneNode(true);
      half.removeAttribute('id');
      half.querySelectorAll('[id]').forEach(e => e.removeAttribute('id'));
      half.setAttribute('clip-path', `url(#${clipId})`);
      half.classList.add('btn', 'half');
      g.parentNode.insertBefore(half, g.nextSibling);
      view.buttons[n] = half;
    });
  }

  // croix directionnelle d'une seule pièce : quatre branches qui s'allument par-dessus
  if (layout.dpad) {
    const g = find(layout.dpad);
    if (g) {
      const b = bbox(g);
      const cx = b.x + b.width / 2, cy = b.y + b.height / 2;
      const half = Math.min(b.width, b.height) / 2, t = half * 0.66, gap = t * 0.12;
      const layer = overlayFor(g, 'dpad-layer');
      const arms = {
        up: [cx - t / 2, cy - half, t, half - gap],
        down: [cx - t / 2, cy + gap, t, half - gap],
        left: [cx - half, cy - t / 2, half - gap, t],
        right: [cx + gap, cy - t / 2, half - gap, t],
      };
      for (const [name, [x, y, w, h]] of Object.entries(arms)) {
        const r = document.createElementNS(SVG_NS, 'rect');
        for (const [k, v] of Object.entries({ x, y, width: w, height: h, rx: t * 0.22 })) r.setAttribute(k, v.toFixed(2));
        r.setAttribute('class', 'dpad-arm');
        layer.appendChild(r);
        view.buttons[name] = r;
      }
    }
  }

  // sticks : un repère suit le mouvement dans la course du stick
  for (const [side, lab] of Object.entries(layout.sticks)) {
    const g = find(lab);
    if (!g) continue;
    g.classList.add('btn');
    const b = bbox(g);
    const cx = b.x + b.width / 2, cy = b.y + b.height / 2, r = Math.min(b.width, b.height) / 2;
    const layer = overlayFor(g, 'stick-overlay');
    layer.innerHTML = `
      <circle cx="${cx}" cy="${cy}" r="${(r * 0.62).toFixed(2)}" class="stick-range"/>
      <g class="stick-out"><circle cx="${cx}" cy="${cy}" r="${(r * 0.2).toFixed(2)}" class="stick-out-dot"/></g>
      <g class="stick-marker"><circle cx="${cx}" cy="${cy}" r="${(r * 0.17).toFixed(2)}" class="stick-dot"/></g>`;
    layer.querySelector('.stick-out').style.display = 'none';
    view.sticks[side] = { group: g, marker: layer.querySelector('.stick-marker'), out: layer.querySelector('.stick-out'), travel: r * 0.62 };
  }

  // gâchettes : la forme se remplit de haut en bas selon la pression, avec le pourcentage
  for (const [name, lab] of Object.entries(layout.triggers)) {
    const g = find(lab);
    if (!g) continue;
    const b = bbox(g);
    const clipId = `clip-${name}-${uid}`;
    const fill = g.cloneNode(true);
    fill.removeAttribute('id');
    fill.querySelectorAll('[id]').forEach(n => n.removeAttribute('id'));
    fill.setAttribute('class', 'gauge');
    fill.setAttribute('clip-path', `url(#${clipId})`);
    defs.insertAdjacentHTML('beforeend', `<clipPath id="${clipId}"><rect x="${b.x}" y="${b.y}" width="${b.width}" height="0"/></clipPath>`);
    g.parentNode.insertBefore(fill, g.nextSibling);
    const textLayer = overlayFor(fill, 'gauge-layer');
    const text = document.createElementNS(SVG_NS, 'text');
    text.setAttribute('x', b.x + b.width / 2);
    text.setAttribute('y', b.y - b.height * 0.1);
    text.setAttribute('class', 'gauge-label');
    text.setAttribute('font-size', (b.width * 0.24).toFixed(2));
    textLayer.appendChild(text);
    view.triggers[name] = { rect: defs.querySelector(`#${clipId} rect`), box: b, label: text };
  }

  // voyant : base éteinte + couche colorée aux bords adoucis, qui reste dans la forme du voyant
  const parent = layout.lightParent ? find(layout.lightParent) : null;
  for (const lab of layout.lights) {
    const g = find(lab, parent);
    if (!g) continue;
    for (const p of g.querySelectorAll('path, rect, ellipse, circle, polygon')) {
      p.style.fill = layout.offColor;
      p.style.stroke = 'none';
    }
    const lit = g.cloneNode(true);
    lit.removeAttribute('id');
    lit.querySelectorAll('[id]').forEach(n => n.removeAttribute('id'));
    lit.setAttribute('class', 'led');
    lit.setAttribute('filter', `url(#led-${uid})`);
    lit.style.opacity = '0';
    g.parentNode.insertBefore(lit, g.nextSibling);
    view.lights.push(lit);
  }

  // pavé tactile : point de contact
  const pad = layout.touchpad ? find(layout.touchpad) : layout.touchFromLights ? find(layout.lights[0], parent) : null;
  if (pad) {
    const b = bbox(pad);
    const inset = { x: b.x + b.width * 0.03, y: b.y + b.height * 0.05, width: b.width * 0.94, height: b.height * 0.9 };
    const dot = document.createElementNS(SVG_NS, 'circle');
    dot.setAttribute('r', (Math.min(b.width, b.height) * 0.06).toFixed(2));
    dot.setAttribute('class', 'touch-dot');
    dot.style.display = 'none';
    overlayFor(pad, 'touch-layer').appendChild(dot);
    view.touch = { dot, box: inset };
  }

  probe.remove();
  return view;
}
