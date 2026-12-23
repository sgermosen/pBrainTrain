// The day and the week of the player. Days only add up: nothing here ever goes back to zero.
import { h } from './dom.js';

const DAYS = [['L', 'lunes'], ['M', 'martes'], ['M', 'miércoles'], ['J', 'jueves'], ['V', 'viernes'], ['S', 'sábado'], ['D', 'domingo']];
const GOOD_WEEK = 4;

/** A ring that closes with the rides of the day. */
export function ring({ rides, goal }) {
  const length = 2 * Math.PI * 15;
  const done = Math.min(1, rides / goal);
  return h('span', { class: `ring${done === 1 ? ' closed' : ''}`, svg: `<svg viewBox="0 0 40 40" aria-hidden="true"><circle cx="20" cy="20" r="15" fill="none" stroke="#E9DDF7" stroke-width="7"/><circle cx="20" cy="20" r="15" fill="none" stroke="currentColor" stroke-width="7" stroke-linecap="round" stroke-dasharray="${done * length} ${length}" transform="rotate(-90 20 20)"${done ? '' : ' opacity="0"'}/></svg>` },
    h('b', {}, String(Math.min(rides, 99))));
}

export const dayText = ({ rides, goal }) => (rides >= goal ? '¡Día cumplido!' : `Hoy ${rides} de ${goal}`);

export const weekDots = ({ week, weekday }) => h('ul', { class: 'week', 'aria-label': `Días de viaje esta semana: ${week.filter(Boolean).length}` }, DAYS.map(([letter, name], i) =>
  h('li', { class: [week[i] ? 'on' : '', i === weekday ? 'today' : ''].join(' ').trim(), 'aria-label': `${name}${week[i] ? ': viajaste' : ''}` }, letter)));

export function weekText({ week, days }) {
  const n = week.filter(Boolean).length;
  const total = `Llevas ${days} ${days === 1 ? 'día' : 'días'} de viaje.`;
  return n >= GOOD_WEEK ? `¡Semana en marcha! ${total}` : `${total} Con ${GOOD_WEEK} por semana, la caldera no se enfría.`;
}

export const dayStrip = (profile) => h('div', { class: 'day-strip' }, ring(profile.today), h('div', {}, h('b', {}, dayText(profile.today)), weekDots(profile)));
