// What somebody who is trying the game out sends back. There is no server, so this text is the only news of how a
// test went: what they played each day, for how long and whether they came back.
import { NAME } from '../art/logo.js';
import { dayName } from './share.js';

const NAMES = { daily: 'expreso', duel: 'reto', rematch: 'revancha', one: 'pregunta de un chat', promise: 'promesa' };
const GAMES = { cards: 'cartas', rocks: 'piedras', till: 'caja', pairs: 'comparar', boss: 'embustes' };

function said({ kind, game, number, won, stars, right, wrong, fuel }) {
  if (kind === 'level') return `${number} ${won ? '★'.repeat(stars) : '✗'}${fuel ? ' con más carbón' : ''}`;
  if (kind === 'later') return 'revancha: ahora no';
  if (kind === 'game') return `juego de ${GAMES[game]} ${won ? '★'.repeat(stars) : '✗'}`;
  return right + wrong === 1 ? `${NAMES[kind]} ${right ? '✓' : '✗'}` : `${NAMES[kind]} ${right}/${right + wrong}`;
}

export function diaryText({ trips, current, stations, profile, skipped }) {
  const days = new Map();
  for (const trip of trips) days.set(trip.day, [...(days.get(trip.day) ?? []), trip]);
  const lines = [...days].map(([day, all]) => `${dayName(day)}, ${Math.max(1, Math.round(all.reduce((sum, t) => sum + t.seconds, 0) / 60))} min: ${all.map(said).join(' · ')}`);
  return [`${NAME} · mi prueba`, ...lines, `Voy por ${current > stations ? `el tramo ${current - stations} de la Vía libre` : `la estación ${current} de ${stations}`}. De acero: ${profile.steel}. Me deben: ${profile.held}.`,
    skipped ? `(Adelanté ${skipped} ${skipped === 1 ? 'día' : 'días'}.)` : null].filter(Boolean).join('\n');
}
