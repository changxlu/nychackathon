import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';

const manifests = import.meta.glob('../../assets/case_*/manifest.json', { eager: true, import: 'default' });
const meshes = import.meta.glob('../../assets/case_*/*.glb', { eager: true, query: '?url', import: 'default' });
const slices = import.meta.glob('../reference/case_*.png', { eager: true, query: '?url', import: 'default' });
const cases = Object.values(manifests).sort((a, b) => a.case_id.localeCompare(b.case_id));
const viewport = document.querySelector('#viewport');
const status = document.querySelector('#status');
const picker = document.querySelector('#case-select');
const layers = document.querySelector('#layers');
const reset = document.querySelector('#reset');
const sourceSlice = document.querySelector('#source-slice');
const colors = { liver: 0xbb655e, gallbladder: 0x9bbf68, cystic_duct: 0xe0c341, cystic_artery: 0xd92c2c,
  common_bile_duct: 0x4f9d5b, stomach: 0xd9a39a, colon: 0xc9a27e, duodenum: 0xd8b08c, pancreas: 0xe3c98f,
  portal_vein_and_splenic_vein: 0x4a5fa8 };

function addLayer(entry, object, material, modality) {
  const name = entry.id.replaceAll('_', ' ');
  const row = document.createElement('div');
  row.className = 'layer';
  const visible = document.createElement('input');
  visible.type = 'checkbox';
  visible.checked = true;
  visible.addEventListener('change', () => { object.visible = visible.checked; });
  const label = document.createElement('label');
  label.append(visible, ' ' + name);
  const origin = document.createElement('small');
  origin.textContent = entry.origin === 'hand_modeled' ? 'Teaching model' : modality + ' segmentation';
  const opacity = document.createElement('input');
  opacity.type = 'range';
  opacity.min = 0;
  opacity.max = 1;
  opacity.step = 0.05;
  opacity.value = 1;
  opacity.setAttribute('aria-label', name + ' opacity');
  opacity.addEventListener('input', () => {
    material.opacity = Number(opacity.value);
    material.transparent = material.opacity < 1;
    material.depthWrite = !material.transparent;
    material.needsUpdate = true;
  });
  const slider = document.createElement('label');
  slider.className = 'opacity';
  slider.append('Opacity', opacity);
  row.append(label, origin, slider);
  layers.append(row);
}

const scene = new THREE.Scene();
scene.background = new THREE.Color(0x10232b);
scene.add(new THREE.HemisphereLight(0xffffff, 0xb4b8bc, 2));
const key = new THREE.DirectionalLight(0xffffff, 2.1);
key.position.set(1, 1, -2);
scene.add(key);
const camera = new THREE.PerspectiveCamera(35, 1, 0.001, 10);
const loader = new GLTFLoader();
let renderer = null;
let controls = null;
let group = null;
let request = 0;

function clearCase() {
  if (group) {
    scene.remove(group);
    group.traverse(child => {
      if (child.isMesh) {
        child.geometry.dispose();
        child.material.dispose();
      }
    });
    group = null;
  }
  layers.replaceChildren();
  reset.disabled = true;
}

// The 2D reference does not depend on WebGL, so it is filled in before any 3D work.
function showSource(manifest) {
  const slice = slices['../reference/' + manifest.case_id + '.png'];
  if (!slice) throw new Error('Missing source slice for ' + manifest.case_id);
  document.querySelector('#case').textContent = manifest.case_id + ' · ' + manifest.modality;
  document.querySelector('#source').textContent = manifest.source;
  document.querySelector('#source-heading').textContent = 'Source ' + manifest.modality;
  document.querySelector('#mri-notice').hidden = manifest.modality === 'CT';
  sourceSlice.querySelector('img').src = slice;
  sourceSlice.href = slice;
}

async function showCase(manifest) {
  const current = ++request;
  clearCase();
  status.hidden = false;
  status.textContent = 'Loading case…';
  if (manifest.schema_version !== 1) throw new Error('Unsupported case manifest version.');
  showSource(manifest);
  if (!renderer) throw new Error('WebGL is unavailable in this browser.');
  const loaded = [];
  for (const entry of manifest.structures) {
    const asset = meshes['../../assets/' + manifest.case_id + '/' + entry.mesh];
    if (!asset) throw new Error('Missing mesh ' + entry.mesh);
    loaded.push([entry, (await loader.loadAsync(asset)).scene]);
  }
  if (current !== request) return;
  group = new THREE.Group();
  group.name = manifest.case_id;
  for (const [entry, object] of loaded) {
    const material = new THREE.MeshStandardMaterial({
      color: colors[entry.id] ?? 0xa9b8af,
      roughness: 0.65,
      side: THREE.DoubleSide
    });
    object.traverse(child => {
      if (!child.isMesh) return;
      // The exported surfaces carry positions only; lighting needs normals.
      if (!child.geometry.attributes.normal) child.geometry.computeVertexNormals();
      child.material = material;
    });
    group.add(object);
    addLayer(entry, object, material, manifest.modality);
  }
  scene.add(group);
  const sphere = new THREE.Box3().setFromObject(group).getBoundingSphere(new THREE.Sphere());
  controls.target.copy(sphere.center);
  const direction = new THREE.Vector3(0.35, -0.55, -1).normalize();
  camera.position.copy(sphere.center).addScaledVector(direction, sphere.radius * 4.4);
  controls.minDistance = sphere.radius * 0.2;
  controls.maxDistance = sphere.radius * 12;
  controls.update();
  controls.saveState();
  reset.disabled = false;
  status.hidden = true;
}

function report(error) {
  status.hidden = false;
  status.textContent = 'Could not open this case. Check WebGL and the local GLB assets. ' + error.message;
}

function start() {
  if (!cases.length) throw new Error('No case manifests found.');
  for (const manifest of cases) picker.add(new Option(manifest.case_id, manifest.case_id));
  picker.addEventListener('change', () => {
    showCase(cases.find(manifest => manifest.case_id === picker.value)).catch(report);
  });
  picker.disabled = false;
  showSource(cases[0]);
  renderer = new THREE.WebGLRenderer({ antialias: true });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  controls = new OrbitControls(camera, renderer.domElement);
  viewport.append(renderer.domElement);
  reset.addEventListener('click', () => controls.reset());
  new ResizeObserver(() => {
    const { width, height } = viewport.getBoundingClientRect();
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
  }).observe(viewport);
  renderer.setAnimationLoop(() => renderer.render(scene, camera));
  return showCase(cases[0]);
}

try {
  start().catch(report);
} catch (error) {
  report(error);
}
