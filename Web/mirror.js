'use strict';
const $ = id => document.getElementById(id);
const screen_ = $('screen'), notice = $('notice'), paint = screen_.getContext('2d');
const pause = ms => new Promise(done => setTimeout(done, ms));

function say(text) {
  notice.textContent = text;
  notice.hidden = !text;
  screen_.hidden = !!text;
}

// ---- Pantalla: se pide siempre el cuadro siguiente al que se tiene; el servidor espera a que lo haya.
async function watch() {
  let version = 0;
  for (;;) {
    try {
      const answer = await fetch('/frame?after=' + version);
      if (answer.status === 401) { location.replace('/'); return; }
      const name = decodeURIComponent(answer.headers.get('X-Phone') || '');
      if (answer.status === 200) {
        const image = await createImageBitmap(await answer.blob());
        if (screen_.width !== image.width || screen_.height !== image.height) {
          screen_.width = image.width;
          screen_.height = image.height;
        }
        paint.drawImage(image, 0, 0);
        image.close();
        version = Number(answer.headers.get('X-Version'));
        document.title = name;
        say('');
      } else if (!name) {
        version = 0;
        say(notice.dataset.none);
      }
    } catch {
      say(notice.dataset.offline);
      await pause(2000);
    }
  }
}

// ---- Ordenes: de una en una y en su sitio. Mientras va una, los movimientos del dedo se quedan en el ultimo.
let queue = [], sending = false;
function send(event) {
  const last = queue[queue.length - 1];
  if (event.t === 'move' && last && last.t === 'move') queue[queue.length - 1] = event;
  else queue.push(event);
  flush();
}
async function flush() {
  if (sending) return;
  sending = true;
  while (queue.length) {
    const events = queue.splice(0, 100);
    try {
      const answer = await fetch('/input', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-Phone-Mirror': '1' },
        body: JSON.stringify(events),
      });
      if (answer.status === 401) { location.replace('/'); return; }
    } catch { queue = []; }
  }
  sending = false;
}

const at = e => {
  const box = screen_.getBoundingClientRect();
  return { x: (e.clientX - box.left) / box.width, y: (e.clientY - box.top) / box.height };
};
let finger = null;
screen_.addEventListener('pointerdown', e => {
  if (finger !== null || e.button !== 0) return;
  finger = e.pointerId;
  screen_.setPointerCapture(finger);
  screen_.focus({ preventScroll: true });
  send({ t: 'down', ...at(e) });
  e.preventDefault();
});
screen_.addEventListener('pointermove', e => { if (e.pointerId === finger) send({ t: 'move', ...at(e) }); });
for (const end of ['pointerup', 'pointercancel']) {
  screen_.addEventListener(end, e => {
    if (e.pointerId !== finger) return;
    finger = null;
    send({ t: 'up', ...at(e) });
  });
}
screen_.addEventListener('contextmenu', e => { e.preventDefault(); send({ t: 'key', k: 'back' }); });
screen_.addEventListener('wheel', e => { e.preventDefault(); send({ t: 'wheel', ...at(e), d: e.deltaY > 0 ? -1 : 1 }); }, { passive: false });

const keys = { Enter: 'enter', Backspace: 'backspace', Delete: 'delete', Escape: 'escape', ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down' };
screen_.addEventListener('keydown', e => {
  if (e.ctrlKey || e.altKey || e.metaKey) return;
  if (keys[e.key]) send({ t: 'key', k: keys[e.key] });
  else if ([...e.key].length === 1) send({ t: 'text', s: e.key });
  else return;
  e.preventDefault();
});

for (const button of document.querySelectorAll('[data-key]'))
  button.addEventListener('click', () => send({ t: 'key', k: button.dataset.key }));
$('write').addEventListener('submit', e => {
  e.preventDefault();
  if ($('text').value) send({ t: 'text', s: $('text').value });
  $('text').value = '';
});
$('logout').addEventListener('click', async () => {
  try { await fetch('/logout', { method: 'POST', headers: { 'X-Phone-Mirror': '1' } }); } catch { /* ya no esta */ }
  location.replace('/');
});
watch();
