// A challenge travels inside its own link, so two people can compare their trains without a server: what the sender
// did and which questions they were. It carries nothing about who sent it: the chat already says that.
import { hash } from '../core/random.js';
import { DAILY } from './world.js';

const TAG = 4;
/** Four letters for each question, enough to find it in the bank of another version. */
export const tagOf = (key) => hash(key).toString(36).padStart(TAG, '0').slice(-TAG);

export const pointsOf = (marks, doubleAt) => marks.filter(Boolean).length + Number(Boolean(marks[doubleAt]));

const LINE = new RegExp(`^#?reto=([0-9a-z]{3,5})\\.([01]{${DAILY.questions}})\\.([0-${DAILY.questions - 1}])\\.([0-9a-z]{${DAILY.questions * TAG}})$`);
const ONE = new RegExp(`^#?esta=([0-9a-z]{${TAG}})$`);

export const packLine = ({ day, marks, doubleAt }, keys) => `reto=${day.toString(36)}.${marks.map(Number).join('')}.${doubleAt}.${keys.map(tagOf).join('')}`;
export const packOne = (key) => `esta=${tagOf(key)}`;

/**
 * Reads the tail of a link. Whatever is not exactly a challenge of ours is nothing.
 * @returns {{ kind: 'line', day, marks, doubleAt, points, keys } | { kind: 'one', key } | null}
 */
export function unpack(text, bank) {
  const find = (tag) => bank.find((q) => tagOf(q.key) === tag)?.key;
  const one = ONE.exec(text);
  if (one) { const key = find(one[1]); return key ? { kind: 'one', key } : null; }
  const line = LINE.exec(text);
  if (!line) return null;
  const marks = [...line[2]].map((mark) => mark === '1');
  const doubleAt = Number(line[3]);
  const keys = line[4].match(new RegExp(`.{${TAG}}`, 'g')).map(find);
  if (keys.some((key) => !key) || new Set(keys).size < keys.length) return null;
  return { kind: 'line', day: parseInt(line[1], 36), marks, doubleAt, points: pointsOf(marks, doubleAt), keys };
}
