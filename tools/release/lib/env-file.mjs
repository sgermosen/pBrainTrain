// The .env of the folder of the keys: a NAME=value on each line. Nothing here shows a value.
import { appendFileSync, existsSync, readFileSync } from 'node:fs';
import { EOL } from 'node:os';
import { Refusal } from './cli.mjs';

export function parseEnv(text) {
  const values = new Map();
  for (const line of text.split(/\r?\n/)) {
    const [, name, value] = /^\s*(?:export\s+)?([A-Za-z_]\w*)\s*=\s*(.*?)\s*$/.exec(line) ?? [];
    if (name) values.set(name, value.replace(/^(["'])(.*)\1$/, '$2'));
  }
  return values;
}

export function readEnv(file) {
  const bytes = readFileSync(file);
  // PowerShell 5 writes UTF-16 with its «>», and lines in UTF-8 at the end of that would break it for everybody.
  if (bytes.includes(0)) throw new Refusal(`${file} is not a text in UTF-8. Save it again with that encoding.`);
  return parseEnv(bytes.toString('utf8'));
}

/** Adds lines at the end, with the line endings that the file already has. What was there is not written again. */
export function addToEnv(file, lines) {
  const before = existsSync(file) ? readFileSync(file, 'utf8') : '';
  const end = before.includes('\r\n') ? '\r\n' : before ? '\n' : EOL;
  appendFileSync(file, `${before && !before.endsWith('\n') ? end : ''}${lines.join(end)}${end}`, { mode: 0o600 });
}
