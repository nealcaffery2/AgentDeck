const diagram = document.querySelector('#experiment');
const stepGroup = document.querySelector('.steps');
const steps = stepGroup.querySelectorAll('button');
const notes = document.querySelectorAll('[data-note]');

function selectStep(step) {
  diagram.dataset.stage = step;
  for (const button of steps) button.setAttribute('aria-pressed', String(button.dataset.step === step));
  for (const note of notes) note.hidden = note.dataset.note !== step;
}
for (const button of steps) {
  button.addEventListener('click', () => selectStep(button.dataset.step));
}
selectStep('brief');
stepGroup.hidden = false;

// Coordinates and paths share the optical plate's viewBox, including when the hero crops on mobile.
const light = document.querySelector('#light');
const lightControl = document.querySelector('#light-control');
const receiver = document.querySelector('#receiver');
const incoming = document.querySelector('#incoming');
const branches = [document.querySelector('#upper'), document.querySelector('#lower')];
const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
const duration = 4400;
let frame = 0;
let elapsed = 0;
let startedAt = 0;

function pulse(path, progress) {
  path.style.opacity = progress > 0 && progress < 1 ? '1' : '0';
  path.setAttribute('pathLength', '1');
  path.style.strokeDasharray = '.085 1.4';
  path.style.strokeDashoffset = String(.085 - progress * 1.085);
}
function paint(time) {
  elapsed = Math.min(time - startedAt, duration);
  const fraction = elapsed / duration;
  pulse(incoming, fraction / .43);
  for (const branch of branches) pulse(branch, (fraction - .43) / .47);
  receiver.style.opacity = String(fraction > .9 ? Math.sin((fraction - .9) * Math.PI * 10) : 0);
  if (elapsed < duration) {
    frame = requestAnimationFrame(paint);
  } else {
    frame = 0;
    light.setAttribute('visibility', 'hidden');
    lightControl.textContent = 'Replay light path';
  }
}
function pauseLight() {
  cancelAnimationFrame(frame);
  frame = 0;
  lightControl.textContent = 'Play light path';
}
function playLight() {
  if (elapsed >= duration) elapsed = 0;
  startedAt = performance.now() - elapsed;
  light.setAttribute('visibility', 'visible');
  lightControl.textContent = 'Pause light path';
  paint(performance.now());
}
lightControl.hidden = false;
lightControl.addEventListener('click', () => frame ? pauseLight() : playLight());
reduceMotion.addEventListener('change', () => {
  if (reduceMotion.matches) {
    pauseLight();
    elapsed = 0;
    light.setAttribute('visibility', 'hidden');
  }
});
if (!reduceMotion.matches) playLight();

const dialog = document.querySelector('dialog');
const film = dialog.querySelector('video');
const filmLink = document.querySelector('#open-film');
if (typeof dialog.showModal === 'function' && film.canPlayType('video/mp4')) {
  filmLink.addEventListener('click', event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    dialog.showModal();
    film.currentTime = 0;
    film.play().catch(() => { /* Native controls remain available for manual playback. */ });
  });
  dialog.addEventListener('close', () => {
    film.pause();
    filmLink.focus();
  });
}
