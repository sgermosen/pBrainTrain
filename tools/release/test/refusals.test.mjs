// The tools as somebody runs them, for what stops them at once. Nothing here has a key, builds or talks to a device.
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { ROOT } from '../lib/project.mjs';
import { run } from '../lib/run.mjs';

const outside = mkdtempSync(join(tmpdir(), 'refusals-'));
const file = join(outside, 'something.txt');
writeFileSync(file, 'x');
/** Another bank of questions, which is not the one that the game carries. */
const content = join(outside, 'content');
for (const folder of ['questions', 'tables']) mkdirSync(join(content, folder), { recursive: true });
for (const table of ['pairs', 'rocks', 'halves']) writeFileSync(join(content, `tables/${table}.es.json`), '[]');
writeFileSync(join(content, 'daily.es.json'), '{ "from": "2026-12-23", "days": [] }');

for (const [what, tool, args, says] of [
  ['a word that does not exist', 'build', ['--keys', outside, '--out', outside, '--rehersal'], /Unknown option '--rehersal'/],
  ['a file that no option asks for', 'build', ['--rehearsal', outside], /Unexpected argument/],
  ['a version without its folders', 'build', ['--rehearsal'], /needs the folder of the key and the one where the versions are kept/],
  ['versions inside the repository', 'build', ['--rehearsal', '--keys', outside, '--out', join(ROOT, 'versions')], /is inside the repository, which is public/],
  ['the key inside the repository', 'build', ['--rehearsal', '--keys', join(ROOT, 'keys'), '--out', outside], /The key is inside a git repository/],
  ['a version whose questions are not the real ones', 'build', ['--keys', outside, '--out', outside], /is not what the questions of .* say now/],
  ['a new key inside the repository', 'new-key', ['--keys', join(ROOT, 'keys'), '--name', 'Somebody'], /is inside a git repository/],
  ['a new key without a name', 'new-key', ['--keys', outside], /the name for the certificate/],
  ['a look at nothing', 'check', [], /needs a package to look at/],
  ['a look at a file that is not there', 'check', [join(outside, 'gone.apk')], /gone\.apk does not exist/],
  ['the key for Google Play inside the repository', 'play-key', ['--keys', outside, '--pepk', file, '--pem', file, '--out', join(ROOT, 'key.zip')], /is inside a git repository/],
  ['a file for Google Play that is there already', 'play-key', ['--keys', outside, '--pepk', file, '--pem', file, '--out', file], /is there already/],
  ['the phone of somebody', 'rehearse', ['--serial', 'ABC123DEF456', '--apk', file, '--aab', file, '--keys', outside], /is not an emulator.*--real-phone/],
  ['a rehearsal without its packages', 'rehearse', ['--serial', 'emulator-5554'], /needs a device, the two packages/],
]) test(`refused: ${what}`, async () => {
  const { code, out, err } = await run(process.execPath, [fileURLToPath(new URL(`../${tool}.mjs`, import.meta.url)), ...args], { env: { BRAINTRAIN_KEYS: '', BRAINTRAIN_RELEASES: '', BRAINTRAIN_CONTENT: content } });
  assert.deepEqual([code, out], [1, '']);
  assert.match(err, /^\nSTOP: /);
  assert.match(err, says);
});
