import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { Refusal } from '../lib/cli.mjs';
import { assertNoneLost, assertSameKey, pickCode, readVersions, writeVersions } from '../lib/versions.mjs';

const made = (...codes) => codes.map((code) => ({ code, name: '1.0.0', certificate: 'AA:BB' }));
const folder = () => mkdtempSync(join(tmpdir(), 'versions-'));

test('a version takes the number after the last one', () => {
  assert.equal(pickCode([], 1), 1);
  assert.equal(pickCode(made(1, 2, 7), 1), 8);
  assert.equal(pickCode(made(1), 40), 40, 'the csproj may start higher');
  assert.equal(pickCode(made(1), 1, '5'), 5);
});

test('a number that nobody would get as an update is refused', () => {
  for (const asked of ['3', '2', '1']) assert.throws(() => pickCode(made(1, 3), 1, asked), (error) => error instanceof Refusal && error.message.includes('4 or more'));
  for (const asked of ['0', '-1', '1.5', '2x', '', '2100000001', '1e3']) assert.throws(() => pickCode([], 1, asked), Refusal, asked);
});

test('every version is signed with the key of the first one', () => {
  assertSameKey([], 'CC:DD');
  assertSameKey(made(1, 2), 'AA:BB');
  assert.throws(() => assertSameKey(made(1, 2), 'CC:DD'), /Version 1 is signed with the certificate AA:BB/);
});

test('a version that was made and is not in the list stops the next one', () => {
  const releases = folder();
  for (const name of ['1.0.0-1', '1.0.0-2-REHEARSAL', '1.0.0-9.unfinished', 'notes']) mkdirSync(join(releases, name));
  assertNoneLost(made(1), releases);
  assertNoneLost([], join(releases, 'not there yet'));
  mkdirSync(join(releases, '1.0.1-2'));
  assert.throws(() => assertNoneLost(made(1), releases), /has a version 2 that versions\.json does not know/);
});

test('the list has a line for each version, and one that cannot be read is never taken for an empty one', () => {
  const file = join(folder(), 'versions.json');
  writeVersions([], file);
  assert.deepEqual(readVersions(file), []);
  writeVersions(made(1, 2), file);
  assert.deepEqual(readVersions(file), made(1, 2));
  assert.equal(readFileSync(file, 'utf8').split('\n').length, 5);
  for (const broken of ['', '[', '{}', 'null', '[{"code":"1"}]', '[null]', '<<<<<<< HEAD\n[]\n']) {
    writeFileSync(file, broken);
    assert.throws(() => readVersions(file), Refusal, broken);
  }
});
