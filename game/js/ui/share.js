// What a player sends to a chat: the daily express as a little train of emoji, or the question that beat them. The text
// is enough to play in the chat itself. The link goes to a page where the same questions are played or, where there is
// none, to the game in the store.
import { NAME } from '../art/logo.js';
import { FLAVORS, icon, svg } from '../art/sprites.js';
import { h } from './dom.js';

const DAY_MS = 24 * 60 * 60 * 1000;
export const dayName = (day) => new Intl.DateTimeFormat('es-DO', { day: 'numeric', month: 'long', timeZone: 'UTC' }).format(new Date(day * DAY_MS));

export const strip = ({ marks, doubleAt = null }) => `🚂${marks.map((ok, i) => (i === doubleAt ? (ok ? '🟨🟨' : '⬛⬛') : ok ? '🟩' : '⬛')).join('')}`;

const lines = (...parts) => parts.filter(Boolean).join('\n');
export const STORE = 'https://play.google.com/store/apps/details?id=com.sgrysoft.chispasmentales';
const linkTo = (base, dare) => (base && dare ? `${base}#${dare}` : STORE);

function taunt({ points, versus }) {
  if (!versus) return '¿Cuántos vagones traes tú?';
  if (points === versus.points) return `Empatamos a ${points}. ¿Quién desempata?`;
  return points > versus.points ? `Te gané ${points} a ${versus.points}. ¿Quién sigue?` : `Me ganaste ${versus.points} a ${points}. Mañana va la revancha.`;
}

// The name goes alone: with anything next to it the line does not fit in the bubble of a chat.
const lineText = (result) => lines(NAME, `Expreso del ${dayName(result.day)}`, `${strip(result)} ${result.points}/${result.best}`, taunt(result));
export const shareText = (result, base) => lines(lineText(result), linkTo(base, result.dare));
export const oneText = ({ text, dare, missed }, base) => lines(NAME, missed ? 'Esta me ganó:' : 'Esta la supe. ¿Y tú?', `«${text}»`, missed ? '¿Tú la sabes?' : null, linkTo(base, dare));

/**
 * A button that shares and tells what became of it. A page inside another one is not allowed to open the share sheet of
 * the phone (`framed`): there it is a link that opens WhatsApp with the text written, and the copy is for any other chat.
 */
function shareButton(cls, label, text, { sound, share, framed }) {
  const button = h(framed ? 'a' : 'button', {
    class: cls, href: framed ? `https://wa.me/?text=${encodeURIComponent(text)}` : null,
    onclick: async () => {
      sound.tap();
      const how = await share(text);
      if (how === 'copied') button.textContent = 'Copiado: pégalo en el chat';
      if (how === 'failed' && !framed) button.textContent = 'No se pudo. Copia el texto a mano';
      setTimeout(() => { button.textContent = label; }, 3200);
    },
  }, label);
  return button;
}

export function shareStrip(result, deps, cls = 'btn sun big') {
  return h('div', { class: 'share' }, h('p', { class: 'share-text' }, lineText(result)), shareButton(cls, result.versus ? 'Devolver el reto' : 'Retar a mi gente', shareText(result, deps.link), deps));
}

export const shareDiary = (text, deps) => shareButton('btn soft', 'Enviar mi prueba', text, deps);
export const shareOne = (fact, deps) => shareButton('btn soft', fact.missed ? 'Esta me ganó: pásala' : 'Pasársela a mi gente', oneText(fact, deps.link), deps);

/** Both trains, one above the other: who knew what. */
export function versusTable({ topics, marks, doubleAt, points }, rival) {
  const cell = (ok, double) => h('td', { class: `${ok ? 'ok' : 'no'}${double ? ' two' : ''}`, 'aria-label': `${ok ? 'sí' : 'no'}${double ? ', doble' : ''}` });
  const row = (name, side) => h('tr', {}, h('th', { scope: 'row' }, name), side.marks.map((ok, i) => cell(ok, i === side.doubleAt)), h('td', { class: 'total' }, String(side.points)));
  const heads = topics.map((topic) => h('th', { scope: 'col', 'aria-label': FLAVORS[topic].name }, h('span', { class: 'fact-icon', style: { '--c': FLAVORS[topic].base }, svg: svg(icon(FLAVORS[topic].icon, '#fff', 3), { x: -13, y: -13, w: 26, h: 26 }) })));
  return h('table', { class: 'versus' }, h('thead', {}, h('tr', {}, h('td'), heads, h('td'))), h('tbody', {}, row('Tú', { marks, doubleAt, points }), row('Reto', rival)));
}
