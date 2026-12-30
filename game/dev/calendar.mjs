// The express of the day is the same for everybody, also between two versions of the game: its days are written in
// daily.es.json, next to the questions. A day that is written does not change. New days leave out what came out in the two months before.
import { hash } from '../js/core/random.js';
import { DAILY } from '../js/engine/world.js';

const DAY_MS = 24 * 60 * 60 * 1000;
const AHEAD = 400;
export const REST = 60;

/**
 * @param book { from: 'YYYY-MM-DD', days: [[five keys]…] }, or null to start one
 * @returns the same book, with every day that can be played and enough days ahead
 */
export function writeDays(book, questions, now) {
  const today = Math.floor(now.getTime() / DAY_MS);
  const from = book ? Date.parse(book.from) / DAY_MS : today - 1;
  const fit = questions.filter((q) => q.difficulty <= DAILY.hardest);
  const byKey = new Map(fit.map((q) => [q.key, q]));
  const days = [];
  for (let day = from; day < today + AHEAD; day++) {
    const recent = new Set(days.slice(-REST).flat());
    const draw = (text) => hash(`${day}:${text}`);
    const best = (topic, taken = []) => fit.filter((q) => q.topic === topic && !recent.has(q.key) && !taken.includes(q.key)).reduce((a, b) => (draw(b.key) < draw(a.key) ? b : a)).key;
    const written = book?.days[day - from];
    if (written) { days.push(written.map((key) => (byKey.has(key) ? key : best(questions.find((q) => q.key === key)?.topic ?? missing(written, byKey, fit), written)))); continue; }
    // The topics that have rested longest go first: all nine come out every two days.
    const rested = (topic) => { const i = days.findLastIndex((keys) => keys.some((key) => byKey.get(key)?.topic === topic)); return i < 0 ? days.length + 1 : days.length - i; };
    const topics = [...new Set(fit.map((q) => q.topic))].sort((a, b) => rested(b) - rested(a) || draw(a) - draw(b)).slice(0, DAILY.questions);
    days.push(topics.map((topic) => best(topic)).sort((a, b) => byKey.get(a).difficulty - byKey.get(b).difficulty || draw(a) - draw(b)));
  }
  return { from: new Date(from * DAY_MS).toISOString().slice(0, 10), days };
}

/** A topic that this day does not have yet, for the place of a question that is gone from the bank. */
const missing = (written, byKey, fit) => fit.find((q) => !written.some((key) => byKey.get(key)?.topic === q.topic)).topic;
