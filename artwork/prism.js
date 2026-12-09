// Source for the four-second optical study. Render 96 frames with Three.js 0.180 at 24 fps.
import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';

const renderer = new THREE.WebGLRenderer({ antialias: true, preserveDrawingBuffer: true });
renderer.setSize(864, 486);
renderer.toneMapping = THREE.ACESFilmicToneMapping;
document.body.append(renderer.domElement);

const scene = new THREE.Scene();
scene.background = new THREE.Color(0xe2dbcc);
scene.environment = new THREE.PMREMGenerator(renderer).fromScene(new RoomEnvironment(), 0.04).texture;
const camera = new THREE.PerspectiveCamera(38, 864 / 486, 0.1, 100);

function addMesh(geometry, material, x = 0, y = 0, z = 0) {
  const mesh = new THREE.Mesh(geometry, material);
  mesh.position.set(x, y, z);
  scene.add(mesh);
  return mesh;
}
function metal(color, metalness, roughness = 0.28) {
  return new THREE.MeshStandardMaterial({ color, metalness, roughness });
}

addMesh(new RoundedBoxGeometry(12, 0.18, 6, 3, 0.06), metal(0xe4dccb, 0.05, 0.85), 0, -0.38);
addMesh(new RoundedBoxGeometry(0.24, 0.81, 0.51, 3, 0.06), metal(0x474f4c, 0.7), 2.8, 0.2);

const triangle = new THREE.Shape();
triangle.moveTo(-0.85, -0.62);
triangle.lineTo(0.85, -0.62);
triangle.lineTo(0, 0.82);
triangle.closePath();
const prism = addMesh(
  new THREE.ExtrudeGeometry(triangle, { depth: 0.66, bevelEnabled: true, bevelSegments: 2, bevelSize: 0.04, bevelThickness: 0.04 }),
  new THREE.MeshPhysicalMaterial({ color: 0xb5d7c5, transparent: true, opacity: 0.33, metalness: 0.3, roughness: 0.09, side: THREE.DoubleSide, depthWrite: false, clearcoat: 1 }),
  -0.65, 0.2
);
prism.rotation.x = -Math.PI / 2;

const source = new THREE.Vector3(-3.3, 0.3, 0);
const fork = new THREE.Vector3(-0.65, 0.3, 0);
const receiver = new THREE.Vector3(2.65, 0.3, 0);
const bends = [new THREE.Vector3(0.9, 0.3, 0.73), new THREE.Vector3(0.9, 0.3, -0.73)];
const tracks = [[source, fork], ...bends.flatMap(bend => [[fork, bend], [bend, receiver]])];
const beam = metal(0x48966d, 0.3);
for (const [start, end] of tracks) {
  const direction = end.clone().sub(start);
  const tube = addMesh(new THREE.CylinderGeometry(0.018, 0.018, direction.length(), 12), beam);
  tube.position.lerpVectors(start, end, 0.5);
  tube.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), direction.normalize());
}
const mint = metal(0x8ce8b8, 0.2);
mint.emissive.setHex(0x387450);
const pulses = bends.map(bend => ({
  mesh: addMesh(new THREE.SphereGeometry(0.083, 24, 12), mint),
  path: [source, fork, bend, receiver]
}));
for (const position of [[-4, 7, 4], [4, 3, -4]]) {
  const light = new THREE.DirectionalLight(0xffffff, 2);
  light.position.set(...position);
  scene.add(light);
}
export function renderFrame(progress) {
  const position = Math.min(2.999, progress * 3);
  const segment = Math.floor(position);
  for (const { mesh, path } of pulses) {
    mesh.position.lerpVectors(path[segment], path[segment + 1], position - segment);
  }
  camera.position.set(0.65, 5.1, 4.2 - progress * 0.32);
  camera.lookAt(-0.15, 0.1, 0);
  renderer.render(scene, camera);
}
renderFrame(0);
