import assert from 'node:assert/strict';
import { mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { deflateRawSync } from 'node:zlib';
import { alignment, PAGE } from '../lib/elf.mjs';
import { openZip } from '../lib/zip.mjs';

const LOAD = 1;
const NOTE = 4;

/** The start of a library: only what says how its pieces go into memory. */
function library(bits, pieces) {
  const wide = bits === 64;
  const [head, size] = wide ? [64, 56] : [52, 32];
  const elf = Buffer.alloc(head + pieces.length * size);
  elf.write('\x7fELF', 'latin1');
  elf.set([wide ? 2 : 1, 1, 1], 4);
  if (wide) elf.writeBigUInt64LE(64n, 32); else elf.writeUInt32LE(52, 28);
  elf.writeUInt16LE(size, wide ? 54 : 42);
  elf.writeUInt16LE(pieces.length, wide ? 56 : 44);
  pieces.forEach(([type, align], i) => {
    elf.writeUInt32LE(type, head + i * size);
    if (wide) elf.writeBigUInt64LE(BigInt(align), head + i * size + 48); else elf.writeUInt32LE(align, head + i * size + 28);
  });
  return elf;
}

/** @param files name and content, kept as they are when the name ends in .so */
function zip(files) {
  const [local, central] = [[], []];
  let at = 0;
  for (const [name, content] of Object.entries(files)) {
    const [text, packed] = [Buffer.from(name), name.endsWith('.so') ? content : deflateRawSync(content)];
    const method = name.endsWith('.so') ? 0 : 8;
    const head = Buffer.alloc(30);
    head.writeUInt32LE(0x04034b50, 0); head.writeUInt16LE(method, 8); head.writeUInt16LE(text.length, 26);
    const entry = Buffer.alloc(46);
    entry.writeUInt32LE(0x02014b50, 0); entry.writeUInt16LE(method, 10); entry.writeUInt32LE(packed.length, 20); entry.writeUInt32LE(content.length, 24); entry.writeUInt16LE(text.length, 28); entry.writeUInt32LE(at, 42);
    local.push(head, text, packed); central.push(entry, text);
    at += head.length + text.length + packed.length;
  }
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(central.length / 2, 10); end.writeUInt32LE(at, 16);
  return Buffer.concat([...local, ...central, end]);
}

test('a library is as aligned as the piece of it that is worst', () => {
  assert.equal(alignment(library(64, [[LOAD, PAGE], [NOTE, 4], [LOAD, PAGE]])), PAGE);
  assert.equal(alignment(library(64, [[LOAD, PAGE], [LOAD, 4096]])), 4096);
  assert.equal(alignment(library(64, [[LOAD, 65536]])) % PAGE, 0);
  assert.equal(alignment(library(32, [[LOAD, 4096]])), 4096);
});

test('what is not a library, or loads nothing, never passes for an aligned one', () => {
  assert.throws(() => alignment(Buffer.from('PK\x03\x04 and something else, longer than a head of ELF, to be read')));
  assert.throws(() => alignment(library(64, [[NOTE, PAGE]])));
});

test('it reads what is packed in a zip and what is not', () => {
  const file = join(mkdtempSync(join(tmpdir(), 'zip-')), 'one.zip');
  writeFileSync(file, zip({ 'assets/game/index.html': Buffer.from('<p>Estación</p>'.repeat(20)), 'lib/x86_64/a.so': Buffer.from([1, 2, 3]) }));
  const { entries, read } = openZip(file);
  assert.deepEqual([...entries.keys()], ['assets/game/index.html', 'lib/x86_64/a.so']);
  assert.equal(read('assets/game/index.html').toString(), '<p>Estación</p>'.repeat(20));
  assert.deepEqual([...read('lib/x86_64/a.so')], [1, 2, 3]);
  assert.throws(() => read('nothing'), /has no nothing/);
  writeFileSync(file, 'not a zip, and long enough to look for its end');
  assert.throws(() => openZip(file), /is not a zip/);
});
