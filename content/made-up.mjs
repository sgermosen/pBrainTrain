// Made-up questions, for whoever has only this repository: as many of each flavour and level as the real ones, so that the
// game, its tests and a build behave the same with both. Nothing is drawn by lot: they always come out equal.
import { readFileSync } from 'node:fs';
import { OPENING } from '../game/js/engine/opening.js';

/** Questions of each level, from 1 to 5. */
const MANY = {
  ciencia: [17, 22, 26, 17, 4], deporte: [13, 28, 35, 20, 4], historia: [15, 23, 28, 15, 3],
  ingenio: [34, 23, 23, 14, 6], mundo: [18, 18, 24, 17, 3], musica: [21, 17, 27, 12, 4],
  palabras: [22, 23, 22, 16, 4], pantalla: [22, 21, 23, 19, 3], sabor: [18, 22, 24, 10, 3],
};
/** The real names that this repository uses: those of the first stations and those of the progress that rehearses an update. */
const { facts, teaser } = JSON.parse(readFileSync(new URL('../tools/release/progress.json', import.meta.url), 'utf8'));
const USED = [...new Set([...Object.values(OPENING).flat(), ...Object.keys(facts), teaser.key])];

const upTo = (many) => Array.from({ length: many }, (_, i) => i + 1);

function question(topic, difficulty, n, name) {
  const four = (word) => [`La buena ${word}`, `Otra ${word}`, `Una más ${word}`, `La última ${word}`];
  return {
    topic, difficulty, key: name ?? `${topic}-de-mentira-${n}`,
    text: `Pregunta de mentira ${n} de ${topic}. ¿Cuál es la buena?`,
    options: four(n),
    why: 'Las preguntas de verdad se guardan en otro lugar. Con estas se puede probar todo el juego.',
    back: n % 16 ? { text: `Otra vez la ${n} de ${topic}, al revés. ¿Cuál era la buena?`, options: four(`de ${n}`) } : null,
    trap: name ? null : n % 9 === 4 ? 'myth' : n % 11 === 6 ? 'trick' : null,
    claim: n % 4 ? { truth: `La ${n} de ${topic} es de mentira.`, lie: `La ${n} de ${topic} es de verdad.` } : null,
  };
}

const questions = Object.entries(MANY).flatMap(([topic, many]) => {
  const names = USED.filter((key) => key.startsWith(`${topic}-`));
  const levels = many.flatMap((count, i) => Array(count).fill(i + 1));
  return levels.map((difficulty, i) => question(topic, difficulty, i + 1, names[i]));
});

const number = new Intl.NumberFormat('es-DO');
/** Comparisons, as they come in the real ones: by how many times, by how much, and with the least first. */
const pairs = [
  ...upTo(4).map((n) => ({ key: `veces-${n}`, ask: `¿Cuál es mayor? (${n})`, unit: 'en total', gap: 1.4, rows: upTo(20).map((i) => Math.round(3 * n * 1.45 ** i)).map((value) => [`El ${number.format(value)}`, value]) })),
  { key: 'letras', ask: '¿Qué letra va primero?', unit: 'del abecedario', least: true, apart: 2, rows: [...'ABCDEFGHIJKLMNOPQRST'].map((letter, i) => [`La ${letter}`, i + 1]) },
  { key: 'siglos', ask: '¿Qué año fue primero?', unit: 'año', least: true, apart: 50, rows: upTo(20).map((i) => [`El ${1000 + i * 50}`, 1000 + i * 50]) },
];
/** Sets of rocks: the times tables. */
const rocks = upTo(8).map((n) => n + 1).map((by) => {
  const no = upTo(10).map((i) => i * by + 1).map(String);
  return { key: `tabla-${by}`, ask: `Rompe solo la TABLA DEL ${by}`, yes: upTo(10).map((i) => String(i * by)), no, notes: Object.fromEntries(no.map((text) => [text, `Le sobra uno: ${text - 1} sí está`])) };
});
const halves = ['cosas', 'duplas', 'refranes', 'capitales', 'autores', 'mas-refranes'].map((key) => ({
  key, pairs: upTo(12).map((n) => (key.includes('refranes') ? [`Empieza el ${n}…`, `…y termina el ${n}`] : [`Mitad ${n}`, `La otra ${n}`])),
}));

/** The same shape as what is read from the folder of the real ones. The calendar of the express starts on a fixed day. */
export const madeUp = { questions, tables: { pairs, rocks, halves }, book: { from: '2026-12-23', days: [] }, today: new Date('2026-12-30T12:00:00Z') };
