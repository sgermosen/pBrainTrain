// Provisional: the yards of the map, until the bots have chosen the boards of the open line.
import { STATIONS } from './world.js';

export const BOARDS = STATIONS.filter((s) => s.type === 'yard' && s.number > 2).map(({ ask, coal, spare, need, lanes, bag, brave }) => ({ ask, coal, spare, need, lanes, bag, ...(brave && { brave }) }));
