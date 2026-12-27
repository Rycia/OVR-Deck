'use strict';
const $ = id => document.getElementById(id);
const pages = Array.from(document.querySelectorAll('article'));
const links = Array.from(document.querySelectorAll('nav a'));
function drawer(open) {
  $('rail').classList.toggle('open', open);
  $('menu').setAttribute('aria-expanded', open);
}
$('menu').onclick = () => drawer(!$('rail').classList.contains('open'));
function route() {
  const found = pages.findIndex(page => '#' + page.id === location.hash);
  const index = Math.max(0, found);
  pages.forEach((page, i) => {
    page.hidden = i !== index;
    if (i === index) links[i].setAttribute('aria-current','page');
    else links[i].removeAttribute('aria-current');
  });
  $('pager').replaceChildren();
  for (const i of [index - 1, index + 1]) {
    if (!links[i]) continue;
    const a = links[i].cloneNode(true);
    a.hidden = false;
    a.textContent = i < index ? '← ' + a.textContent : a.textContent + ' →';
    $('pager').append(a);
  }
  drawer(false);
  document.title = links[index].textContent + ' · OVR Deck';
  if (location.hash) pages[index].querySelector('h1').focus({preventScroll:true});
  window.scrollTo(0,0);
  const item = links[index];
  if (item.offsetTop < $('rail').scrollTop || item.offsetTop + 60 > $('rail').scrollTop + $('rail').clientHeight)
    $('rail').scrollTop = Math.max(0, item.offsetTop - 100);
}
window.addEventListener('hashchange', route);
const texts = pages.map(page => page.textContent.toLowerCase());
$('search').oninput = () => {
  const words = $('search').value.toLowerCase().trim().split(/\s+/);
  links.forEach((link, i) => link.hidden = !words.every(w => texts[i].includes(w)));
  $('empty').hidden = links.some(a => !a.hidden);
  document.querySelectorAll('nav strong').forEach(el => el.hidden = words[0] !== '');
};
$('rail').onclick = e => {
  if (e.target.closest('a')) {
    $('search').value = '';
    $('search').oninput();
    drawer(false);
  }
};
document.addEventListener('keydown', e => {
  if (e.key === 'Escape') { $('search').blur(); drawer(false); }
  if (e.key === '/' && !e.target.matches('input,select')) {
    e.preventDefault(); drawer(true); $('rail').scrollTop = 0; $('search').focus();
  }
});
const points = [
  [25,19,'Player display','Browse songs, set a grid and choose headphone routing. Use the trigger.'],
  [27,40,'Load, sync and loop','Hold LOAD to replace a paused track. SYNC follows the other player. 4 LOOP repeats four beats.'],
  [24,55,'Jog wheel','Scrub when paused or bend speed while playing.'],
  [34,56,'Tempo','Move the cap to adjust speed. Center it for original tempo.'],
  [15,75,'Cue and play','CUE marks or returns. PLAY becomes PAUSE during playback.'],
  [27,77,'Hot cues','Store and recall four numbered positions.'],
  [50,19,'Alignment display','Compare the two grids around the fixed central playhead.'],
  [43,50,'Channel strip','Gain, three EQ bands and a filter. The meter reads before the channel fader.'],
  [50,46,'Center controls','UP and DN step through tracks. MAIN adjusts output. CUE / MIX and PHONES control monitoring.'],
  [42,68,'PFL','Audition this channel before raising it into the mix.'],
  [58,76,'Channel level','Raise this fader to bring B into the mix.'],
  [50,77,'Crossfader','Blend from A on the left to B on the right.'],
  [8,66,'Rail','Grab with both hands to move the booth in height and depth.']
];
for (const [i,[x,y,title,help]] of points.entries()) {
  const btn = document.createElement('button');
  btn.style.left = x + '%'; btn.style.top = y + '%';
  btn.textContent = i + 1;
  btn.setAttribute('aria-label', (i+1) + ' · ' + title);
  btn.onclick = () => {
    for (const b of $('pins').children) b.setAttribute('aria-pressed', b === btn);
    $('tip').textContent = (i+1) + ' · ' + title + ' — ' + help;
  };
  $('pins').append(btn);
}
$('pins').firstChild.click();
for (const [name,description] of Object.entries({
  Studio:'Brushed graphite, black plastic and steel.',
  Clean:'Porcelain white with silver hardware and dark print.',
  Noir:'High contrast, fine film grain and monochrome displays.',
  Catscratch:'Worn kraft paper, coiled cardboard platters and stamped paws.',
  Cyber:'Scratched paint with neon circuit traces and a mechanical eye.',
  Luxury:'Gold trim, laurel and filigree over satin black.',
  Sunset:'Coral to tangerine with a sunset stamp.',
  Marine:'Teal to seafoam with a breaking wave.',
  Edge:'Barbed wire, a horned skull and distressed black paint.',
  'Furality Somna':'Gold constellations, indigo panels and pastel pads.',
  'Furality Ultra':'Arcade sprays, cyan and pink halftones and multicolor pads.',
  Preset:'The editable Painter starter with teal enamel and copper trim.'
})) {
  const btn = document.createElement('button');
  btn.textContent = name;
  btn.onclick = () => {
    for (const b of $('swatches').children) b.setAttribute('aria-pressed', b === btn);
    $('skin').src = $('fullSkin').href = 'images/' + name + '.webp';
    $('skin').alt = name + ' finish';
    $('material').textContent = name + ' · ' + description;
  };
  $('swatches').append(btn);
}
$('swatches').firstChild.click();
$('light').onchange = () => $('lighting').src = 'images/' + ($('light').checked?'Studio':'GlowOff') + '.webp';
function budget() {
  const ms = 1000 / Number($('hz').value);
  $('budget').textContent = ms.toFixed(2) + ' ms per frame. Your overlay time represents ' + (100 * Math.max(0, Number($('cost').value)) / ms).toFixed(1) + '% of that interval.';
}
$('hz').onchange = $('cost').oninput = budget;
budget();
function showMap() {
  const q = $('binding').value.trim().toLowerCase();
  const rows = window.mappings[$('profile').value].filter(row => row.join(' ').toLowerCase().includes(q));
  $('matches').textContent = rows.length + ' of 42 controls';
  $('mapping').replaceChildren();
  for (const row of rows) {
    const tr = document.createElement('tr');
    for (const value of row) tr.insertCell().textContent = value;
    $('mapping').append(tr);
  }
}
for (const name of Object.keys(window.mappings)) $('profile').add(new Option(name,name));
$('profile').onchange = $('binding').oninput = showMap;
document.querySelectorAll('[data-host]').forEach(a => a.onclick = () => {
  $('profile').value = a.dataset.host; $('binding').value = ''; showMap();
});
showMap();
route();
