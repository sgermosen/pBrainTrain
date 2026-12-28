// The progress of a player, to see that an update keeps it. progress.json is what the first version leaves after three days
// of play, with so many coins that nobody could take it for a new game.
import { readFileSync } from 'node:fs';
import { isDeepStrictEqual } from 'node:util';

const DAY_MS = 24 * 60 * 60 * 1000;

export const player = () => JSON.parse(readFileSync(new URL('../progress.json', import.meta.url), 'utf8'));

/** For the game it is still the day after the last ride: later than that it greets who comes back, over the map. @param date of the phone, as 2027-01-31 */
export const asIfToday = (progress, date) => ({ ...progress, offset: progress.today.day * DAY_MS - Date.parse(date) });

/** What an update lost or changed. That it was saved some more times is nothing, and a new version may bring new fields. */
export const lost = (before, after) => Object.keys(before).filter((field) => field !== 'saves' && !isDeepStrictEqual(before[field], after[field]));
