const film = document.querySelector('#deck-film');
const playButton = document.querySelector('#play');
const playLabel = playButton.querySelector('span');

if (film.canPlayType('video/mp4')) {
  film.controls = false;
  playButton.hidden = false;
  playButton.addEventListener('click', async () => {
    if (!film.paused) {
      film.pause();
      return;
    }
    try {
      if (film.ended) film.currentTime = 0;
      await film.play();
    } catch {
      playLabel.textContent = 'Retry 3D view';
    }
  });
  function syncPlayback() {
    playButton.classList.toggle('playing', !film.paused);
    playLabel.textContent = film.ended ? 'Replay 3D view' : film.paused ? 'Play 3D view' : 'Pause 3D view';
  }
  for (const event of ['play', 'pause', 'ended']) film.addEventListener(event, syncPlayback);
}
const diagram = document.querySelector('.diagram');
const steps = [...document.querySelectorAll('details[data-stage]')];
for (const step of steps) {
  step.addEventListener('toggle', () => {
    diagram.dataset.stage = steps.find(item => item.open)?.dataset.stage || '';
  });
}
