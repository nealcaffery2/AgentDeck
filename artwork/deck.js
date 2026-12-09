// Release-film scene. Coordinates are centred on the three removable provider modules.
import * as T from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';

const renderer = new T.WebGLRenderer({antialias:true, preserveDrawingBuffer:true});
renderer.setSize(1024, 836);
renderer.toneMapping = T.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.2;
document.body.append(renderer.domElement);
const scene = new T.Scene();
scene.background = new T.Color('#141719');
const pmrem = new T.PMREMGenerator(renderer);
scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
const camera = new T.OrthographicCamera(-3.55, 3.55, 2.9, -2.9, .1, 100);
const deck = new T.Group();
scene.add(deck);
function metal(color, roughness = .32, metalness = .8) {
  return new T.MeshStandardMaterial({color, roughness, metalness});
}
const graphite = metal('#373c40'), edge = metal('#7f898b'), black = metal('#161b1c');
const silver = metal('#c6cdca', .23), ceramic = metal('#262c2e', .47, .47);
const pcb = metal('#275c49', .38, .6), contact = metal('#c1a475');
const mint = new T.MeshStandardMaterial({color:0x83dbab, emissive:0x67c394, emissiveIntensity:.7,metalness:.45,roughness:.23});
const lens = metal('#788b85', .22, .88);
function box(parent, x,y,z,w,h,d,material,radius=.025) {
  const mesh = new T.Mesh(new RoundedBoxGeometry(w,h,d,2,Math.min(radius,h/2,w/2,d/2)),material);
  mesh.position.set(x,y,z);
  parent.add(mesh);
  return mesh;
}
function decal(parent, canvas, x,y,z,w,h,top=false) {
  const texture = new T.CanvasTexture(canvas);
  texture.colorSpace = T.SRGBColorSpace;
  texture.anisotropy = renderer.capabilities.getMaxAnisotropy();
  const mesh = new T.Mesh(new T.PlaneGeometry(w,h),new T.MeshBasicMaterial({map:texture,transparent:true,depthWrite:false,polygonOffset:true,polygonOffsetFactor:-2}));
  if (top) mesh.rotation.x = -Math.PI/2;
  mesh.position.set(x,y,z);
  parent.add(mesh);
}
function drawing(w,h,paint) {
  const canvas = document.createElement('canvas');
  canvas.width=w; canvas.height=h;
  paint(canvas.getContext('2d'));
  return canvas;
}
function stripeMark(c,x,y,s) {
  c.save(); c.translate(x,y); c.scale(s,s);
  for(let i=0;i<3;i++){
    c.beginPath(); c.moveTo(0,18+i*21); c.lineTo(68,i*21); c.lineTo(68,11+i*21); c.lineTo(0,29+i*21); c.fill();
  }
  c.restore();
}
function faceLabel(name, id) {
  return drawing(1024,96,c=>{
    c.fillStyle='#b4c9c1'; c.font='bold 46px monospace'; c.fillText(name,20,69);
    c.font='28px monospace';c.fillText(id,832,59);
    for(let i=0;i<18;i++) c.fillRect(625+i*7,30, i%4===0?4:2,36);
  });
}
const lidPrint=drawing(1200,850,c=>{
  c.strokeStyle='#5f6a69';c.lineWidth=2;
  c.beginPath(); c.roundRect(30,30,1140,790,50); c.stroke();
  for(let i=0;i<8;i++){c.fillStyle='#747d7a';c.fillRect(118+i*25,103,13,4);}
  c.fillStyle='#a7dec1';stripeMark(c,100,211,1.8);
  c.fillStyle='#d2dcd7'; c.font='bold 130px Arial';c.fillText('AgentDeck',92,598);
  c.font='24px monospace';c.fillStyle='#a5b1aa';c.fillText('ORCHESTRATION  /  WINDOWS x64',100,665);
  c.textAlign='right';c.fillText('AD—02',1090,130);
  for(let i=0;i<34;i++) c.fillRect(867+i*6,670, i%3+1,45);
});
const boardPrint = drawing(1024,768,c=>{
  c.lineWidth=2;
  for(let i=0;i<32;i++){
    const y=45+i*21;
    for(const sign of [-1,1]){
      c.save();c.translate(512,0);c.scale(sign,1);
      c.strokeStyle=i%4===0?'#91d9ab':'#699983';
      c.beginPath();c.moveTo(460,y);c.lineTo(365,y);
      c.lineTo(317,y+(i%6)*8-18);c.lineTo(176+(i%7)*9,y+(i%6)*8-18);c.stroke();
      c.fillStyle='#c7c29c';c.fillRect(456,y-3,6,6);c.restore();
    }
  }
});
const modules=[];
for (const [i,name] of ['OLLAMA','CLAUDE CODE','CODEX'].entries()) {
  const part=new T.Group();deck.add(part);modules.push(part);
  box(part,0,-.18,0,3.90,.13,2.9,black,.09);
  box(part,0,-.12,0,4.03,.085,2.98,edge,.055);
  box(part,0,.02,0,4.14,.25,3.04,graphite,.085);
  box(part,0,.19,0,4.02,.12,2.96,i===2?ceramic:pcb,.055);
  decal(part,faceLabel(name,'0'+(3-i)),0,.022,1.523,3.31,.205);
  for(const sign of [-1,1]){
    for(let j=0;j<20;j++) box(part,sign*2.073,.013,-1.15+j*.119,.013,.10,.042,black,.006);
    for(const z of [-1.22,1.22]){
      const screw=new T.Mesh(new T.CylinderGeometry(.069,.069,.018,16),silver);
      screw.position.set(sign*1.77,.258,z);part.add(screw);
      box(part,sign*1.77,.269,z,.077,.006,.017,black,.003).rotation.y=.6;
    }
  }
  if(i===2) decal(part,lidPrint,0,.253,0,3.94,2.86,true);
  else {
    decal(part,boardPrint,0,.254,0,3.91,2.85,true);
    box(part,0,.299,-.02,.91,.09,.75,ceramic);
    for(let j=0;j<16;j++) {
      box(part,-1.32+j*.173,.27,1.33,.091,.013,.12,contact,.005);
    }
    for(let j=0;j<8;j++) for(const sign of [-1,1])
      box(part,sign*(.67+j*.13),.279,-.69,.089,.05,.19,lens,.006);
  }
  box(part,-1.77,.015,1.525,.13,.035,.013,mint,.004);
}
const guides=new T.Group(); deck.add(guides);
for(const x of [-1.64,1.64]) for(const z of [-1.15,1.15]){
  const pin=new T.Mesh(new T.CylinderGeometry(.022,.022,1,12), edge);
  pin.position.set(x,0,z); guides.add(pin);
}
function light(x,y,z,color,intensity){
  const l=new T.DirectionalLight(color,intensity);l.position.set(x,y,z);scene.add(l);
}
light(-3,6,4,0xffffff,2.1);light(3,2,-4,0xadf6cf,2.5);
export function renderFrame(t){
  // A closed stack opens into an exploded view, then settles back into register.
  const phase = (1-Math.cos(t*Math.PI*2))/2;
  const separation = .56 + .91*phase;
  modules.forEach((item,i)=>{
    item.position.set((i-1)*.19*phase,(i-1)*separation,0);
    item.rotation.y=(i-1)*.09*phase;
  });
  guides.scale.y=2*separation;
  const angle=.54+.22*Math.sin(t*Math.PI*2-.5);
  camera.position.set(Math.sin(angle)*9,5.4,Math.cos(angle)*9);camera.lookAt(0,.04,0);
  renderer.render(scene,camera);
}
renderFrame(.42);
