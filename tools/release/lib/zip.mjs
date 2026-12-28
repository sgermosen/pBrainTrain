// Reads an APK, a bundle or any other zip, without unpacking it.
import { readFileSync } from 'node:fs';
import { inflateRawSync } from 'node:zlib';

const END = 0x06054b50;
const ENTRY = 0x02014b50;

/** @returns {{ entries: Map<string, { size: number, packed: number, stored: boolean }>, read(name: string): Buffer }} */
export function openZip(file) {
  const data = readFileSync(file);
  let end = data.length - 22;
  while (end >= 0 && data.readUInt32LE(end) !== END) end -= 1;
  if (end < 0) throw new Error(`${file} is not a zip, or it was cut short.`);
  const count = data.readUInt16LE(end + 10);
  if (count === 0xffff) throw new Error(`${file} has too many files for this reader.`);
  const entries = new Map();
  let at = data.readUInt32LE(end + 16);
  for (let i = 0; i < count; i++) {
    if (data.readUInt32LE(at) !== ENTRY) throw new Error(`The list of files of ${file} is broken.`);
    const [name, extra, comment] = [28, 30, 32].map((offset) => data.readUInt16LE(at + offset));
    entries.set(data.toString('utf8', at + 46, at + 46 + name), { stored: data.readUInt16LE(at + 10) === 0, packed: data.readUInt32LE(at + 20), size: data.readUInt32LE(at + 24), at: data.readUInt32LE(at + 42) });
    at += 46 + name + extra + comment;
  }
  return {
    entries,
    read(name) {
      const entry = entries.get(name);
      if (!entry) throw new Error(`${file} has no ${name}.`);
      const start = entry.at + 30 + data.readUInt16LE(entry.at + 26) + data.readUInt16LE(entry.at + 28);
      const packed = data.subarray(start, start + entry.packed);
      return entry.stored ? packed : inflateRawSync(packed);
    },
  };
}
