import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import manifest from '../../assets/case_001/manifest.json';

const meshes = import.meta.glob('../../assets/case_001/*.glb', { eager: true, query: '?url', import: 'default' });
const viewport = document.querySelector('#viewport');
const status = document.querySelector('#status');
const sourceSlice = document.querySelector('#source-slice');
sourceSlice.href = sourceSlice.querySelector('img').src;
const colors = { liver: 0xbb655e, gallbladder: 0x9bbf68 };

function addLayer(entry, object, material) {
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
  origin.textContent = entry.origin === 'hand_modeled' ? 'Teaching model' : 'CT segmentation';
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
  document.querySelector('#layers').append(row);
}

async function start() {
  if (manifest.schema_version !== 1) throw new Error('Unsupported case manifest version.');
  document.querySelector('#case').textContent = manifest.case_id + ' · ' + manifest.modality;
  document.querySelector('#source').textContent = manifest.source;
  const renderer = new THREE.WebGLRenderer({ antialias: true });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  viewport.append(renderer.domElement);
  const scene = new THREE.Scene();
  scene.background = new THREE.Color(0x10232b);
  scene.add(new THREE.HemisphereLight(0xffffff, 0xb4b8bc, 2));
  const key = new THREE.DirectionalLight(0xffffff, 2.1);
  key.position.set(1, 1, -2);
  scene.add(key);
  const group = new THREE.Group();
  scene.add(group);
  const camera = new THREE.PerspectiveCamera(35, 1, 0.001, 10);
  const controls = new OrbitControls(camera, renderer.domElement);
  const loader = new GLTFLoader();
  for (const entry of manifest.structures) {
    const asset = meshes['../../assets/case_001/' + entry.mesh];
    if (!asset) throw new Error('Missing mesh ' + entry.mesh);
    const { scene: object } = await loader.loadAsync(asset);
    const material = new THREE.MeshStandardMaterial({
      color: colors[entry.id] ?? 0xa9b8af,
      roughness: 0.65,
      side: THREE.DoubleSide
    });
    object.traverse(child => { if (child.isMesh) child.material = material; });
    group.add(object);
    addLayer(entry, object, material);
  }
  const sphere = new THREE.Box3().setFromObject(group).getBoundingSphere(new THREE.Sphere());
  controls.target.copy(sphere.center);
  const direction = new THREE.Vector3(0.35, -0.55, -1).normalize();
  camera.position.copy(sphere.center).addScaledVector(direction, sphere.radius * 4.4);
  controls.minDistance = sphere.radius * 0.2;
  controls.maxDistance = sphere.radius * 12;
  controls.update();
  controls.saveState();
  const reset = document.querySelector('#reset');
  reset.disabled = false;
  reset.addEventListener('click', () => controls.reset());
  const resize = new ResizeObserver(() => {
    const { width, height } = viewport.getBoundingClientRect();
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
  });
  resize.observe(viewport);
  renderer.setAnimationLoop(() => renderer.render(scene, camera));
  status.hidden = true;
}

start().catch(error => {
  status.textContent = 'Could not open this case. Check WebGL and the local GLB assets. ' + error.message;
});
