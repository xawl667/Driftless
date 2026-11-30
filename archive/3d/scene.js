// Scène 3D : la manette (vrai modèle) flotte au centre ; seul son voyant porte la couleur.
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import { EffectComposer } from 'three/examples/jsm/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/examples/jsm/postprocessing/RenderPass.js';
import { OutputPass } from 'three/examples/jsm/postprocessing/OutputPass.js';

/**
 * Modèles disponibles. Repère des maillages : x = droite, y = vers l'arrière, z = haut.
 * Chaque groupe de pièces dit dans quel maillage chercher et à quelle commande correspond chaque îlot.
 */
const nearest = (anchors, maxDist = Infinity) => island => {
  let best = null, bestD = Infinity;
  for (const [name, a] of Object.entries(anchors)) {
    const d = Math.hypot(island.center.x - a[0], island.center.y - a[1], a.length > 2 ? island.center.z - a[2] : 0);
    if (d < bestD) { bestD = d; best = name; }
  }
  return bestD <= maxDist ? best : null;
};

const MODELS = {
  ds4: {
    url: 'models/ds4.glb',
    width: 30.6,
    offset: [0, -9.5, 0],
    light: { mesh: { name: 'Back' }, maskScale: 5.0 },
    groups: [
      { mesh: { name: 'Buttons' }, classify: nearest({
        left: [-11.06, 12.93], down: [-9.61, 11.48], up: [-9.61, 14.39], right: [-8.15, 12.93],
        share: [-6.25, 16.02], ps: [0, 8.46], options: [6.25, 16.02],
        square: [7.42, 12.93], cross: [9.61, 10.74], triangle: [9.61, 15.13], circle: [11.81, 12.93],
      }) },
      { mesh: { name: 'Joysticks' }, classify: i => (i.center.x < 0 ? 'l3' : 'r3') },
      { mesh: { name: 'Triggers' }, classify: i => (i.center.x < 0 ? 'l' : 'r') + (i.center.z > -1.3 ? '1' : '2') },
    ],
    touchpad: { mesh: { name: 'Touch_pad' }, ledStrip: true },
    touch: { center: [0, 14.7, 3.3], width: 9.6, top: 17.2, height: 5.0 },
  },
  // « Playstation 5 Dualsense » par AHarmlessPotato (Sketchfab), licence CC BY 4.0
  dualsense: {
    url: 'models/dualsense.glb',
    width: 2.0,
    offset: [0, 0, 0],
    resetNodeTransforms: true,   // export Sketchfab : on revient au repère des maillages
    forceOpaque: true,
    light: { mesh: { material: '1011' }, maskScale: 1.6 },
    groups: [
      { mesh: { material: '1001' }, classify: nearest({
        left: [-0.72, 0.28, 0.29], down: [-0.63, 0.18, 0.29], up: [-0.62, 0.37, 0.29], right: [-0.53, 0.27, 0.29],
        square: [0.48, 0.28, 0.31], cross: [0.62, 0.13, 0.29], triangle: [0.62, 0.42, 0.30], circle: [0.77, 0.28, 0.29],
        share: [-0.47, 0.5, 0.3], options: [0.47, 0.5, 0.3],
        l3: [-0.32, 0, 0.34], r3: [0.32, 0, 0.34],
        ps: [0, 0.005, 0.265], mic: [0, -0.11, 0.22],
        l1: [-0.62, 0.59, 0.08], l2: [-0.61, 0.57, -0.11], r1: [0.62, 0.59, 0.08], r2: [0.61, 0.57, -0.11],
      }, 0.07) },
    ],
    touch: { center: [0, 0.38, 0.318], width: 0.78, top: 0.56, height: 0.34 },
  },
};

THREE.Cache.enabled = true;

const WORLD_WIDTH = 16;
const CAMERA_HOME = new THREE.Vector3(-3, 13, 39);
const REST_TILT = 0.38;   // au repos : arrière relevé, la manette se présente vers l'utilisateur
const LIFT = 1.2;         // hauteur de lévitation
const UP = new THREE.Vector3(0, 1, 0);
const GYRO_DPS = 1 / 16.4;
const DEG = Math.PI / 180;
const PRESS_GLOW = new THREE.Color(0.55, 0.58, 0.65); // appui : léger éclat neutre (la couleur reste au voyant)

/** Sépare une géométrie en îlots de triangles connectés (chaque bouton est un îlot). */
function splitIslands(geometry) {
  const pos = geometry.attributes.position;
  const idx = geometry.index.array;
  const parent = new Int32Array(pos.count);
  for (let i = 0; i < parent.length; i++) parent[i] = i;
  const find = x => { while (parent[x] !== x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
  const union = (a, b) => { a = find(a); b = find(b); if (a !== b) parent[a] = b; };
  const seen = new Map();
  for (let i = 0; i < pos.count; i++) {
    const k = `${Math.round(pos.getX(i) * 1000)},${Math.round(pos.getY(i) * 1000)},${Math.round(pos.getZ(i) * 1000)}`;
    const j = seen.get(k);
    if (j === undefined) seen.set(k, i); else union(i, j);
  }
  for (let t = 0; t < idx.length; t += 3) { union(idx[t], idx[t + 1]); union(idx[t], idx[t + 2]); }
  const groups = new Map();
  for (let t = 0; t < idx.length; t += 3) {
    const r = find(idx[t]);
    if (!groups.has(r)) groups.set(r, []);
    groups.get(r).push(idx[t], idx[t + 1], idx[t + 2]);
  }
  return [...groups.values()].map(tris => {
    const g = new THREE.BufferGeometry();
    for (const [name, attr] of Object.entries(geometry.attributes)) g.setAttribute(name, attr);
    g.setIndex(tris);
    const box = new THREE.Box3();
    const v = new THREE.Vector3();
    for (const i of tris) box.expandByPoint(v.fromBufferAttribute(pos, i));
    g.boundingBox = box;
    g.computeBoundingSphere();
    return { geometry: g, box, center: box.getCenter(new THREE.Vector3()) };
  });
}

function mergeIslands(list) {
  if (list.length === 1) return list[0].geometry;
  const g = list[0].geometry.clone();
  g.setIndex(list.flatMap(i => Array.from(i.geometry.index.array)));
  return g;
}

/**
 * LED intégrée : un cœur lumineux très fin et une diffusion qui s'éteint en quelques dixièmes de millimètre,
 * en additif (ne dessine rien quand la LED est éteinte, ne voile pas le fond).
 */
function createLedMaterial() {
  return new THREE.ShaderMaterial({
    uniforms: { uColor: { value: new THREE.Color(0, 0, 0) }, uIntensity: { value: 0 } },
    vertexShader: `
      varying vec2 vUv;
      void main() { vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`,
    fragmentShader: `
      uniform vec3 uColor;
      uniform float uIntensity;
      varying vec2 vUv;
      void main() {
        float y = (vUv.y - 0.5) * 2.0;                 // -1..1 dans l'épaisseur
        float x = abs(vUv.x - 0.5) * 2.0;              // 0 au centre, 1 aux extrémités
        float core = exp(-pow(y / 0.11, 2.0));         // cœur lumineux fin
        float glow = exp(-pow(y / 0.42, 2.0)) * 0.28;  // diffusion au ras du liseré
        float ends = 1.0 - smoothstep(0.86, 1.0, x);   // extrémités qui s'estompent
        float a = (core + glow) * ends * uIntensity;
        vec3 c = mix(uColor, vec3(1.0), core * 0.08 * clamp(uIntensity, 0.0, 1.0));
        gl_FragColor = vec4(c * a, a);
      }`,
    transparent: true,
    depthWrite: false,
    blending: THREE.AdditiveBlending,
    polygonOffset: true,
    polygonOffsetFactor: -2,
  });
}

/** Éclairage neutre commun à la vue 3D et aux vignettes. */
function addNeutralLights(scene, shadows) {
  scene.add(new THREE.HemisphereLight(0xd8dde8, 0x16181d, 0.9));
  const key = new THREE.DirectionalLight(0xffffff, 2.2);
  key.position.set(-8, 18, 12);
  if (shadows) {
    key.castShadow = true;
    key.shadow.mapSize.set(2048, 2048);
    Object.assign(key.shadow.camera, { left: -14, right: 14, top: 14, bottom: -14, near: 1, far: 60 });
    key.shadow.radius = 8;
    key.shadow.bias = -0.0004;
    key.shadow.normalBias = 0.05;
  }
  scene.add(key);
  const fill = new THREE.DirectionalLight(0xf2f4f8, 0.8);
  fill.position.set(10, 6, 14);
  scene.add(fill);
  for (const x of [-14, 14]) {
    const rim = new THREE.DirectionalLight(0xffffff, 1.5);
    rim.position.set(x, 6, -12);
    scene.add(rim);
  }
}

/** Le voyant : on ne garde que le masque de la texture émissive, et son plastique ne se mélange pas au blanc. */
function patchLightMaterial(mat, maskScale = 5.0) {
  mat.onBeforeCompile = shader => {
    shader.fragmentShader = shader.fragmentShader.replace('#include <emissivemap_fragment>', `
      #ifdef USE_EMISSIVEMAP
        vec4 emissiveColor = texture2D( emissiveMap, vEmissiveMapUv );
        float lightMask = clamp( max( emissiveColor.r, max( emissiveColor.g, emissiveColor.b ) ) * ${maskScale.toFixed(2)}, 0.0, 1.0 );
        totalEmissiveRadiance *= lightMask;
        diffuseColor.rgb *= 1.0 - lightMask * 0.92;
      #endif`).replace('#include <opaque_fragment>', `
      #ifdef USE_EMISSIVEMAP
        // zone du voyant : seule la lumière de la LED compte (pas de reflet blanc qui délave la teinte)
        outgoingLight = mix( outgoingLight, totalEmissiveRadiance + outgoingLight * 0.1, lightMask );
      #endif
      #include <opaque_fragment>`);
  };
  mat.customProgramCacheKey = () => 'light' + maskScale;
  mat.needsUpdate = true;
}

function findMesh(model, m) {
  let found = null;
  model.traverse(o => {
    if (found || !o.isMesh) return;
    if (m.name && o.name.replace(/_\d+$/, '') === m.name) found = o;
    if (m.material && o.material?.name === m.material) found = o;
  });
  return found;
}

/** Prépare un modèle : pièces animables, voyant, pavé tactile. */
function buildRig(gltf, cfg) {
  const model = gltf.scene;
  const unit = cfg.width / 30.6; // taille de référence : le modèle DS4
  if (cfg.resetNodeTransforms) {
    model.traverse(o => { if (!o.isMesh) { o.position.set(0, 0, 0); o.quaternion.identity(); o.scale.set(1, 1, 1); } });
  }
  model.traverse(o => {
    if (!o.isMesh) return;
    o.castShadow = true;
    if (cfg.forceOpaque && o.material.transparent) { o.material.transparent = false; o.material.depthWrite = true; }
  });
  const holder = new THREE.Group();
  holder.rotation.x = -Math.PI / 2;
  holder.scale.setScalar(WORLD_WIDTH / cfg.width);
  model.position.set(...cfg.offset);
  holder.add(model);

  const rig = { holder, parts: {}, sticks: {}, triggers: {}, lightMat: null, led: null, touchpad: null, touchRest: 0, touchDot: null, press: 0.28 * unit };

  const addPart = (src, geometry, pivotPoint, name) => {
    const mat = src.material.clone();
    mat.emissive = new THREE.Color(0);
    const mesh = new THREE.Mesh(geometry, mat);
    mesh.position.copy(pivotPoint).negate();
    mesh.castShadow = true;
    const pivot = new THREE.Group();
    pivot.position.copy(pivotPoint);
    pivot.add(mesh);
    src.parent.add(pivot);
    if (name) rig.parts[name] = { pivot, rest: pivotPoint.z, mat, t: 0 };
    return { pivot, mat };
  };

  // voyant : la texture émissive d'origine est bleue, on n'en garde que l'intensité
  const light = findMesh(model, cfg.light.mesh);
  if (light) {
    rig.lightMat = light.material;
    patchLightMaterial(rig.lightMat, cfg.light.maskScale);
  }

  // pièces animées : chaque îlot de triangles est rattaché à une commande (ou reste fixe)
  for (const group of cfg.groups) {
    const src = findMesh(model, group.mesh);
    if (!src) continue;
    const byName = new Map();
    const fixed = [];
    for (const island of splitIslands(src.geometry)) {
      const name = group.classify(island);
      if (!name) { fixed.push(island); continue; }
      if (!byName.has(name)) byName.set(name, []);
      byName.get(name).push(island);
    }
    for (const [name, list] of byName) {
      const box = list.reduce((b, i) => b.union(i.box), new THREE.Box3());
      const c = box.getCenter(new THREE.Vector3());
      const geo = mergeIslands(list);
      if (name === 'l3' || name === 'r3') {
        rig.sticks[name] = addPart(src, geo, new THREE.Vector3(c.x, c.y, box.min.z), name).pivot;
      } else if (name === 'l2' || name === 'r2') {
        rig.triggers[name] = addPart(src, geo, new THREE.Vector3(c.x, box.max.y, box.max.z)); // charnière en haut
      } else {
        addPart(src, geo, new THREE.Vector3(c.x, c.y, box.max.z), name);
      }
    }
    // ce qui n'est pas une commande reste en place dans le maillage d'origine
    if (fixed.length) src.geometry = mergeIslands(fixed);
    else src.removeFromParent();
  }

  const touchpad = cfg.touchpad && findMesh(model, cfg.touchpad.mesh);
  if (touchpad) {
    rig.touchpad = touchpad;
    rig.touchRest = touchpad.position.z;
  }
  if (touchpad && cfg.touchpad.ledStrip) {
    // liseré lumineux en haut du pavé tactile (comme la DS4 v2) : le voyant reste visible de face
    const tp = touchpad.geometry.attributes.position;
    let maxY = -Infinity;
    for (let i = 0; i < tp.count; i++) maxY = Math.max(maxY, tp.getY(i));
    let zTop = -Infinity, minX = Infinity, maxX = -Infinity;
    for (let i = 0; i < tp.count; i++) {
      const y = tp.getY(i);
      if (y < maxY - 1.4 || y > maxY - 0.8) continue;
      zTop = Math.max(zTop, tp.getZ(i));
      minX = Math.min(minX, tp.getX(i)); maxX = Math.max(maxX, tp.getX(i));
    }
    const strip = new THREE.Mesh(new THREE.PlaneGeometry((maxX - minX) * 0.8, 0.62), createLedMaterial());
    strip.position.set((minX + maxX) / 2, maxY - 1.1, zTop + 0.025);
    strip.renderOrder = 2;
    touchpad.parent.add(strip);
    rig.led = strip.material;
  }

  // point de contact sur le pavé tactile
  rig.touchDot = new THREE.Mesh(
    new THREE.CircleGeometry(0.42 * unit, 32),
    new THREE.MeshBasicMaterial({ color: 0xe8eaf0, transparent: true, opacity: 0.85, depthWrite: false }),
  );
  rig.touchDot.visible = false;
  rig.touchDot.position.set(...cfg.touch.center);
  (touchpad?.parent ?? findMesh(model, cfg.light.mesh)?.parent ?? model).add(rig.touchDot);
  return rig;
}

export function createScene(canvas, { onLoaded } = {}) {
  const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true, powerPreference: 'high-performance' });
  renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
  renderer.toneMapping = THREE.NeutralToneMapping;
  renderer.toneMappingExposure = 1.0;
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFShadowMap;

  const scene = new THREE.Scene();
  const pmrem = new THREE.PMREMGenerator(renderer);
  scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
  scene.environmentIntensity = 0.6;

  const camera = new THREE.PerspectiveCamera(30, 1, 0.1, 300);
  camera.position.copy(CAMERA_HOME);

  const controls = new OrbitControls(camera, canvas);
  controls.target.set(0, 1, 0.5);
  controls.enableDamping = true;
  controls.enablePan = false;
  controls.minDistance = 16;
  controls.maxDistance = 60;
  controls.maxPolarAngle = Math.PI * 0.49;
  controls.rotateSpeed = 0.7;

  // la molette ne zoome que si elle est utilisée sur la zone 3D libre (pas sous le panneau)
  canvas.addEventListener('wheel', e => {
    const hit = document.elementFromPoint(e.clientX, e.clientY);
    if (hit !== canvas) e.stopImmediatePropagation();
  }, { capture: true });

  // ---------- éclairage neutre : formes lisibles même sur fond noir ----------
  addNeutralLights(scene, true);

  // sol invisible : ne garde qu'une ombre douce (visible sur un fond clair)
  const floor = new THREE.Mesh(new THREE.CircleGeometry(60, 64), new THREE.ShadowMaterial({ opacity: 0.4 }));
  floor.rotation.x = -Math.PI / 2;
  floor.position.y = -4;
  floor.receiveShadow = true;
  scene.add(floor);

  const pad = new THREE.Group();
  scene.add(pad);

  // ---------- modèles ----------
  const loader = new GLTFLoader();
  const rigs = {};        // url -> Promise<rig>
  let rig = null;
  let wantedKind = null;
  const lightColor = new THREE.Color(), lightState = { intensity: 0, led: 0 };

  function rigFor(kind) {
    const cfg = MODELS[kind] ?? MODELS.ds4;
    if (!rigs[cfg.url]) rigs[cfg.url] = loader.loadAsync(cfg.url).then(g => buildRig(g, cfg));
    return rigs[cfg.url];
  }

  async function setModel(kind) {
    if (kind === wantedKind) return;
    wantedKind = kind;
    const next = await rigFor(kind);
    if (wantedKind !== kind) return; // un autre choix est arrivé entre-temps
    if (rig !== next) {
      if (rig) pad.remove(rig.holder);
      rig = next;
      pad.add(rig.holder);
      applyLight();
      pad.updateMatrixWorld(true);
      const box = new THREE.Box3().setFromObject(rig.holder);
      floor.position.y = box.min.y - 2.6;
      controls.target.set(0, (box.min.y + box.max.y) / 2 + LIFT * 0.6, 0.4);
    }
    onLoaded?.();
  }

  function applyLight() {
    if (rig?.lightMat) {
      rig.lightMat.emissive.copy(lightColor);
      rig.lightMat.emissiveIntensity = lightState.intensity;
    }
    if (rig?.led) {
      rig.led.uniforms.uColor.value.copy(lightColor);
      rig.led.uniforms.uIntensity.value = lightState.led;
    }
  }

  // ---------- rendu ----------
  const composer = new EffectComposer(renderer);
  composer.addPass(new RenderPass(scene, camera));
  composer.addPass(new OutputPass());

  function resize() {
    const w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return;
    renderer.setSize(w, h, false);
    composer.setSize(w, h);
    camera.aspect = w / h;
    camera.setViewOffset(w, h, Math.min(190, w * 0.14), 0, w, h);
    camera.updateProjectionMatrix();
  }
  new ResizeObserver(resize).observe(canvas);
  resize();

  let input = null, motion = false, interacting = false, lastInteract = performance.now();
  controls.addEventListener('start', () => { interacting = true; });
  controls.addEventListener('end', () => { interacting = false; lastInteract = performance.now(); });

  const lerp = (a, b, k) => a + (b - a) * k;
  const clock = new THREE.Clock();

  // ---------- fusion gyroscope + accéléromètre ----------
  // Repère capteurs (DS4 et DualSense) = repère de la scène : +X droite, +Y haut, +Z vers le joueur.
  const restQ = new THREE.Quaternion().setFromEuler(new THREE.Euler(REST_TILT, 0, 0));
  const targetQ = new THREE.Quaternion(), idleQ = new THREE.Quaternion(), idleE = new THREE.Euler();
  const imuQ = new THREE.Quaternion();
  const bias = new THREE.Vector3();
  const va = new THREE.Vector3(), vg = new THREE.Vector3(), vw = new THREE.Vector3(), ve = new THREE.Vector3();
  const dq = new THREE.Quaternion(), corr = new THREE.Quaternion(), partial = new THREE.Quaternion();
  const eul = new THREE.Euler();
  let imuReady = false;

  function updateImu(s, dt) {
    va.set(s.accel[0], s.accel[1], s.accel[2]);
    vg.set(s.gyro?.[0] || 0, s.gyro?.[1] || 0, s.gyro?.[2] || 0).multiplyScalar(GYRO_DPS);
    const g = va.length() / 8192;
    if (!imuReady) {
      imuQ.setFromUnitVectors(va.clone().normalize(), UP);
      bias.copy(vg);
      imuReady = true;
      return;
    }
    const still = vw.copy(vg).sub(bias).length() < 4 && Math.abs(g - 1) < 0.08;
    if (still) bias.lerp(vg, 0.02);
    vw.copy(vg).sub(bias).multiplyScalar(DEG);
    const angle = vw.length() * dt;
    if (angle > 1e-5) imuQ.multiply(dq.setFromAxisAngle(vw.normalize(), angle));
    if (Math.abs(g - 1) < 0.35) {
      ve.copy(va).normalize().applyQuaternion(imuQ);
      corr.setFromUnitVectors(ve, UP);
      imuQ.premultiply(partial.identity().slerp(corr, still ? 0.08 : 0.025));
    }
    eul.setFromQuaternion(imuQ, 'YXZ');
    imuQ.premultiply(dq.setFromAxisAngle(UP, -eul.y * (still ? 0.02 : 0.004)));
    imuQ.normalize();
  }

  function frame() {
    const dt = Math.min(clock.getDelta(), 0.05);
    const t = clock.elapsedTime;
    const k = 1 - Math.pow(0.0001, dt);
    const s = input || {};

    pad.position.y = LIFT + Math.sin(t * 1.1) * 0.22;
    if (motion && s.accel && (s.accel[0] || s.accel[1] || s.accel[2])) {
      updateImu(s, dt);
      targetQ.copy(restQ).multiply(imuQ);
      pad.quaternion.slerp(targetQ, Math.min(1, k * 2.5));
    } else {
      imuReady = false;
      idleE.set(Math.sin(t * 0.7) * 0.035, Math.sin(t * 0.45) * 0.06, Math.sin(t * 0.9) * 0.025);
      targetQ.copy(restQ).multiply(idleQ.setFromEuler(idleE));
      pad.quaternion.slerp(targetQ, k * 0.6);
    }

    controls.autoRotate = !motion && !interacting && performance.now() - lastInteract > 6000;
    controls.autoRotateSpeed = 0.35;
    controls.update();

    if (rig) {
      for (const [name, p] of Object.entries(rig.parts)) {
        p.t = lerp(p.t, s[name] ? 1 : 0, k * 1.4);
        p.pivot.position.z = p.rest - p.t * (name === 'l3' || name === 'r3' ? rig.press * 1.4 : rig.press);
        p.mat.emissive.copy(PRESS_GLOW).multiplyScalar(p.t * 0.5);
      }
      for (const [name, [ax, ay]] of [['l3', ['lx', 'ly']], ['r3', ['rx', 'ry']]]) {
        const pv = rig.sticks[name];
        if (!pv) continue;
        pv.rotation.x = lerp(pv.rotation.x, (s[ay] || 0) * 0.4, k * 1.5);
        pv.rotation.y = lerp(pv.rotation.y, (s[ax] || 0) * 0.4, k * 1.5);
      }
      for (const name of ['l2', 'r2']) {
        const tr = rig.triggers[name];
        if (!tr) continue;
        const v = s[name] || 0;
        tr.pivot.rotation.x = lerp(tr.pivot.rotation.x, -v * 0.42, k * 1.5);
        tr.mat.emissive.copy(PRESS_GLOW).multiplyScalar(v * 0.4);
      }
      if (rig.touchpad) rig.touchpad.position.z = lerp(rig.touchpad.position.z, rig.touchRest - (s.touchpad ? rig.press * 0.65 : 0), k * 1.4);
      if (rig.touchDot) {
        rig.touchDot.visible = !!s.touch;
        if (s.touch) {
          const c = (MODELS[wantedKind] ?? MODELS.ds4).touch;
          rig.touchDot.position.x = (s.touch[0] - 0.5) * c.width;
          rig.touchDot.position.y = c.top - s.touch[1] * c.height;
        }
      }
    }

    composer.render();
    requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);

  return {
    /** Couleur du voyant uniquement. Intensité perçue équilibrée entre les teintes. */
    setColor([r, g, b]) {
      const lum = Math.max(r, g, b) / 255;
      if (lum > 0) lightColor.setRGB(r / 255 / lum, g / 255 / lum, b / 255 / lum, THREE.SRGBColorSpace);
      else lightColor.setRGB(0, 0, 0);
      const L = 0.2126 * lightColor.r + 0.7152 * lightColor.g + 0.0722 * lightColor.b;
      // intensité strictement proportionnelle au curseur (0 = éteint) et plafonnée à la couleur exacte :
      // au-delà, le rendu délave la teinte (rouge -> corail, bleu -> lavande)
      void L;
      lightState.intensity = lum;
      lightState.led = lum;
      applyLight();
    },
    setModel,
    hasModel: kind => !!MODELS[kind],
    setInput(s) { input = s; },
    setMotion(on) { motion = on; },
    resetView() { camera.position.copy(CAMERA_HOME); imuReady = false; lastInteract = performance.now(); },
    debugCamera(x, y, z) { camera.position.set(x, y, z); lastInteract = performance.now() + 1e9; },
  };
}

/**
 * Vignette fixe d'un modèle (vue trois quarts, même cadrage pour tous), rendue une seule fois en image.
 * Renvoie null si le modèle 3D n'est pas installé.
 */
export async function renderModelThumbnail(kind, width = 560, height = 320) {
  const cfg = MODELS[kind];
  if (!cfg) return null;
  const gltf = await new GLTFLoader().loadAsync(cfg.url);

  const canvas = document.createElement('canvas');
  canvas.width = width; canvas.height = height;
  const r = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true, preserveDrawingBuffer: true });
  r.toneMapping = THREE.NeutralToneMapping;
  const sc = new THREE.Scene();
  const pm = new THREE.PMREMGenerator(r);
  sc.environment = pm.fromScene(new RoomEnvironment(), 0.04).texture;
  sc.environmentIntensity = 0.6;
  addNeutralLights(sc, false);

  const holder = new THREE.Group();
  holder.rotation.x = -Math.PI / 2;
  holder.scale.setScalar(WORLD_WIDTH / cfg.width);
  if (cfg.resetNodeTransforms) {
    gltf.scene.traverse(o => { if (!o.isMesh) { o.position.set(0, 0, 0); o.quaternion.identity(); o.scale.set(1, 1, 1); } });
  }
  gltf.scene.position.set(...cfg.offset);
  holder.add(gltf.scene);
  gltf.scene.traverse(o => {
    if (!o.isMesh) return;
    if (cfg.forceOpaque && o.material.transparent) { o.material.transparent = false; o.material.depthWrite = true; }
    if (o.material.emissiveMap) { patchLightMaterial(o.material, cfg.light.maskScale); o.material.emissiveIntensity = 0; }
  });

  const pose = new THREE.Group();            // trois quarts : légère rotation et manette présentée vers l'avant
  pose.rotation.set(REST_TILT * 0.8, -0.62, 0, 'YXZ');
  pose.add(holder);
  sc.add(pose);
  pose.updateMatrixWorld(true);
  // même cadrage pour tous les modèles : la sphère englobante remplit la vignette
  const sphere = new THREE.Box3().setFromObject(pose).getBoundingSphere(new THREE.Sphere());
  const cam = new THREE.PerspectiveCamera(26, width / height, 0.1, 400);
  const halfFov = THREE.MathUtils.degToRad(cam.fov / 2);
  const dist = sphere.radius / Math.sin(Math.min(halfFov, Math.atan(Math.tan(halfFov) * cam.aspect))) * 0.6;
  cam.position.copy(sphere.center).add(new THREE.Vector3(0, 0.26, 1).normalize().multiplyScalar(dist));
  cam.lookAt(sphere.center);
  r.render(sc, cam);
  const url = canvas.toDataURL('image/png');
  pm.dispose(); r.dispose(); r.forceContextLoss();
  return url;
}
