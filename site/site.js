// The download buttons use releases/latest, which Publish-Latest.ps1 moves to each new main commit; name that build.
fetch('https://api.github.com/repos/nealcaffery2/AgentDeck/releases/latest')
  .then(r => r.ok ? r.json() : null)
  .then(r => { if (r?.tag_name) document.querySelector('#release-version').textContent = r.tag_name; })
  .catch(() => {});

const film = document.querySelector('#deck-film');
// Some browsers ignore the autoplay attribute until the video is in view; nudge it.
film.play().catch(() => {});
const diagram = document.querySelector('.diagram');
const steps = [...document.querySelectorAll('details[data-stage]')];
for (const step of steps) {
  step.addEventListener('toggle', () => {
    diagram.dataset.stage = steps.find(item => item.open)?.dataset.stage || '';
  });
}

// Page-wide galaxy behind everything. Three star layers and a faint nebula drift toward where the mouse points, and lag behind the scroll.
(() => {
  const canvas = document.querySelector('#galaxy');
  const gl = canvas && canvas.getContext('webgl', { antialias: false, alpha: false });
  if (!gl) return; // the plain charcoal page background stays
  const sh = (type, src) => { const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s); return s; };
  const prog = gl.createProgram();
  gl.attachShader(prog, sh(gl.VERTEX_SHADER, 'attribute vec2 p;void main(){gl_Position=vec4(p,0.,1.);}'));
  gl.attachShader(prog, sh(gl.FRAGMENT_SHADER, `
precision highp float;
uniform vec2 uRes, uShift;
uniform float uT, uPx;
float hash(vec2 p){ p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p){ vec2 i = floor(p), f = fract(p); f = f * f * (3. - 2. * f);
  return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
float fbm(vec2 p){ float v = 0., a = .5; for (int i = 0; i < 4; i++) { v += a * noise(p); p = p * 2.03 + 7.1; a *= .5; } return v; }
float stars(vec2 p){ vec2 g = floor(p), f = fract(p) - .5;
  float d = length(f - (vec2(hash(g + 7.1), hash(g + 3.7)) - .5) * .7);
  float twinkle = .78 + .22 * sin(uT * (.6 + 1.6 * hash(g + 2.2)) + 6.28 * hash(g + 9.4));
  return step(.87, hash(g)) * smoothstep(.035 + .075 * hash(g + 5.9), 0., d) * (.3 + .7 * hash(g + 1.3)) * twinkle; }
void main(){
  vec2 px = gl_FragCoord.xy / uPx;
  vec2 uv = (px + uShift * .1) / 900.;
  vec3 col = vec3(.078, .09, .098);
  float band = exp(-pow((uv.y - uv.x * .45 - .15) * 1.5, 2.)); // a diagonal arm of the galaxy
  float cloud = fbm(uv * 2.2 + uT * .006);
  col += vec3(.1, .4, .3) * pow(cloud, 2.4) * (.1 + .3 * band);
  col += vec3(.1, .17, .3) * pow(fbm(uv * 1.3 - 4.7 - uT * .004), 3.) * .22;
  col *= 1. - .22 * smoothstep(.55, .3, fbm(uv * 3.1 + 11.)) * band; // dust lanes
  col += vec3(.75, .92, .86) * (stars((px + uShift * .2) / 52.) * .3 + stars((px + uShift * .5) / 36. + 13.) * .5 + stars((px + uShift) / 27. + 41.) * .62) * (1. + .5 * band);
  col += (hash(gl_FragCoord.xy) - .5) / 255.;
  gl_FragColor = vec4(col, 1.);
}`));
  gl.linkProgram(prog);
  if (!gl.getProgramParameter(prog, gl.LINK_STATUS)) return;
  gl.useProgram(prog);
  gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  const at = gl.getAttribLocation(prog, 'p');
  gl.enableVertexAttribArray(at);
  gl.vertexAttribPointer(at, 2, gl.FLOAT, false, 0, 0);
  const u = n => gl.getUniformLocation(prog, n);
  const [uRes, uShift, uT, uPx] = ['uRes', 'uShift', 'uT', 'uPx'].map(u);

  let dpr = 1, mx = 0, my = 0, sx = 0, sy = 0, raf = 0;
  const size = () => {
    dpr = Math.min(devicePixelRatio || 1, 1.5);
    canvas.width = Math.round(innerWidth * dpr); canvas.height = Math.round(innerHeight * dpr);
    gl.viewport(0, 0, canvas.width, canvas.height);
  };
  const frame = now => {
    sx += (mx - sx) * .05; sy += (my - sy) * .05; // ease toward the pointer
    gl.uniform2f(uRes, canvas.width, canvas.height);
    gl.uniform2f(uShift, sx * .09, -sy * .09 - scrollY * .22);
    gl.uniform1f(uT, now / 1000); gl.uniform1f(uPx, dpr);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    raf = requestAnimationFrame(frame);
  };
  addEventListener('resize', size);
  addEventListener('pointermove', e => { mx = e.clientX - innerWidth / 2; my = e.clientY - innerHeight / 2; });
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) { cancelAnimationFrame(raf); raf = 0; } else if (!raf) raf = requestAnimationFrame(frame);
  });
  size();
  raf = requestAnimationFrame(frame);
})();
