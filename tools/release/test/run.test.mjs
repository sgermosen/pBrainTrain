import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { Refusal } from '../lib/cli.mjs';
import { must, run } from '../lib/run.mjs';

const node = (script, options, ...args) => [process.execPath, ['-e', script, ...args], options];
const secret = { A_PASSWORD: 'nobody-uses-this-one' };

test('a password reaches the program in its environment, and what it says of it goes nowhere', async () => {
  const log = join(mkdtempSync(join(tmpdir(), 'run-')), 'log.txt');
  const { code, out, err } = await run(...node('console.log(process.env.A_PASSWORD.length, `[${process.env.A_PASSWORD}]`); console.error(process.env.A_PASSWORD); process.exitCode = 3;', { secret, log }));
  assert.deepEqual([code, out, err], [3, '20 [********]\n', '********\n']);
  assert.ok(!readFileSync(log, 'utf8').includes(secret.A_PASSWORD));
  assert.equal(readFileSync(log, 'utf8').match(/\*{8}/g).length, 2);
  assert.equal(process.env.A_PASSWORD, undefined);
  await assert.rejects(must(...node('console.log(process.env.A_PASSWORD); process.exitCode = 1;', { secret })), (error) => /ended with 1/.test(error.message) && error.message.includes('********') && !error.message.includes(secret.A_PASSWORD));
});

test('what is given to a program is never read as an order', async () => {
  const odd = ['a b', '"quoted"', '$HOME %PATH%', '; exit 1', 'ñ', ''];
  const { out } = await must(...node('console.log(JSON.stringify(process.argv.slice(1)));', {}, ...odd));
  assert.deepEqual(JSON.parse(out), odd);
});

test('a program that is not there is told in a sentence, and one that never ends is stopped', async () => {
  await assert.rejects(run('a-program-that-nobody-has', []), Refusal);
  assert.match(String((await run(...node('setInterval(() => {}, 1000);', { timeout: 300 }))).code), /stopped by/);
});
