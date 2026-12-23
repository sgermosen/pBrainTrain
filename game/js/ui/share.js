// The daily express as a little train of emoji: the wagons you coupled, the ones you did not and where you put the double.
import { h } from './dom.js';

const DAY_MS = 24 * 60 * 60 * 1000;
export const dayName = (day) => new Intl.DateTimeFormat('es-DO', { day: 'numeric', month: 'long', timeZone: 'UTC' }).format(new Date(day * DAY_MS));

export const strip = ({ marks, doubleAt = null }) => `🚂${marks.map((ok, i) => (i === doubleAt ? (ok ? '🟨🟨' : '⬛⬛') : ok ? '🟩' : '⬛')).join('')}`;

export function shareText(result, link) {
  const { day, points, best } = result;
  return [`Expreso del día · ${dayName(day)}`, `${strip(result)} ${points}/${best}`, '¿Cuántos vagones traes tú?', link].filter(Boolean).join('\n');
}

export function shareStrip(result, { sound, link, share }) {
  const text = shareText(result, link);
  const button = h('button', {
    class: 'btn sun big',
    onclick: async () => {
      sound.tap();
      const how = await share(text);
      if (how === 'copied') button.textContent = 'Copiado: pégalo en el chat';
      if (how === 'failed') button.textContent = 'Mantén pulsado el texto para copiarlo';
      setTimeout(() => { button.textContent = 'Retar a mi gente'; }, 3200);
    },
  }, 'Retar a mi gente');
  return h('div', { class: 'share' }, h('p', { class: 'share-text' }, text), button);
}
