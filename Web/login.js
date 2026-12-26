'use strict';
const $ = id => document.getElementById(id);
$('eye').addEventListener('click', () => { $('password').type = $('password').type === 'password' ? 'text' : 'password'; });
$('form').addEventListener('submit', async e => {
  e.preventDefault();
  $('enter').disabled = true;
  $('error').textContent = '';
  try {
    const answer = await fetch('/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-Phone-Mirror': '1' },
      body: JSON.stringify({ user: $('user').value, password: $('password').value }),
    });
    if (answer.ok) { location.replace('/'); return; }
    $('error').textContent = (await answer.json()).error;
  } catch {
    $('error').textContent = $('error').dataset.offline;
  }
  $('enter').disabled = false;
});
$('user').focus();
