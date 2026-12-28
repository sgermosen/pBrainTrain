import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { Refusal } from '../lib/cli.mjs';
import { addToEnv, parseEnv, readEnv } from '../lib/env-file.mjs';

const at = (content) => { const file = join(mkdtempSync(join(tmpdir(), 'env-')), '.env'); if (content !== undefined) writeFileSync(file, content); return file; };

test('it reads a .env as everybody writes them', () => {
  assert.deepEqual([...parseEnv('# a note\r\nONE=1\r\n  export TWO = "a = b" \n\nTHREE=\'x\'\nnothing here\nFOUR=')], [['ONE', '1'], ['TWO', 'a = b'], ['THREE', 'x'], ['FOUR', '']]);
});

test('what it had stays as it was, to the last byte, and what comes goes after it with the same line endings', () => {
  for (const [before, after] of [['ONE=á\r\nTWO=2', 'ONE=á\r\nTWO=2\r\nA=1\r\nB=2\r\n'], ['ONE=1\n', 'ONE=1\nA=1\nB=2\n'], ['ONE=1', 'ONE=1\nA=1\nB=2\n']]) {
    const file = at(before);
    addToEnv(file, ['A=1', 'B=2']);
    assert.equal(readFileSync(file, 'utf8'), after);
  }
  const file = at();
  addToEnv(file, ['A=1']);
  assert.equal(readEnv(file).get('A'), '1');
});

test('one that is not UTF-8 is not touched', () => {
  assert.throws(() => readEnv(at(Buffer.from('\uFEFFONE=1\r\n', 'utf16le'))), Refusal);
});
