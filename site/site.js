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
