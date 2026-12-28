// The day and the week of the player. Days only add up: nothing here ever goes back to zero.
import { star, svg } from '../art/sprites.js';
import { h, refuse } from './dom.js';

const DAYS = [['L', 'lunes'], ['M', 'martes'], ['M', 'miércoles'], ['J', 'jueves'], ['V', 'viernes'], ['S', 'sábado'], ['D', 'domingo']];
const GOOD_WEEK = 4;
const DONE = '<path d="M-7,.5 L-2,5.5 L7.5,-5" fill="none" stroke="currentColor" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/>';

/** One ride closes the ring, and a great day puts a star in it. */
export function ring({ rides, great }) {
  const mark = rides >= great ? star() : rides ? DONE : '';
  return h('span', { class: `ring${rides ? ' closed' : ''}`, 'aria-hidden': true, svg: svg(`<circle r="15" fill="none" stroke="currentColor" stroke-width="6"/>${mark}`, { x: -20, y: -20, w: 40, h: 40 }) });
}

export const dayText = ({ rides, great }) => (rides >= great ? '¡Gran día!' : rides ? '¡Hoy ya cuenta!' : 'Viaje de hoy');

export const weekDots = ({ week, weekday }) => h('ul', { class: 'week', 'aria-label': `Días de viaje esta semana: ${week.filter(Boolean).length}` }, DAYS.map(([letter, name], i) =>
  h('li', { class: [week[i] ? 'on' : '', i === weekday ? 'today' : ''].join(' ').trim(), 'aria-label': `${name}${week[i] ? ': viajaste' : ''}` }, letter)));

export function weekText({ week, days }) {
  if (!days) return 'Con un viaje, el día ya cuenta. Con tres, es un gran día.';
  const total = `Llevas ${days} ${days === 1 ? 'día' : 'días'} de viaje.`;
  return week.filter(Boolean).length >= GOOD_WEEK ? `¡Semana en marcha! ${total}` : `${total} El tren te espera cuando quieras.`;
}

export const dayStrip = (profile) => h('div', { class: `day-strip${profile.today.rides ? ' met' : ''}` }, ring(profile.today), h('div', {}, h('b', {}, dayText(profile.today)), weekDots(profile)));

/** What opens tomorrow. */
export const teaserCard = (text, lead = 'Mañana, la primera pregunta es esta:') => (text ? h('div', { class: 'teaser', onclick: ({ currentTarget }) => refuse(currentTarget) }, h('small', {}, lead), h('b', {}, text)) : null);
