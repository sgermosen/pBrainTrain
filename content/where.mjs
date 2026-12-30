// The questions live in a private repository, so that this one can be public and still leave something to guess. Its
// folder goes next to this one, or wherever BRAINTRAIN_CONTENT says. Without it, the game is packed with made-up ones.
import { existsSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const asked = process.env.BRAINTRAIN_CONTENT;
const folder = resolve(asked || fileURLToPath(new URL('../../_braintrain-private/content', import.meta.url)));
const isThere = existsSync(join(folder, 'questions'));
if (asked && !isThere) throw new Error(`BRAINTRAIN_CONTENT says ${folder}, and it has no questions inside.`);

/** The folder of the real questions, or null where they are not. */
export const CONTENT = isThere ? folder : null;
