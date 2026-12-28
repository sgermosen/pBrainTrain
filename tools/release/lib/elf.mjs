// What a native library (.so) says about how it wants to be loaded.

const LOAD = 1;
export const PAGE = 16 * 1024;

/** The pieces of a library that go to memory (PT_LOAD). */
export function segments(elf) {
  if (elf.length < 64 || elf.readUInt32BE(0) !== 0x7f454c46) throw new Error('It is not an ELF library.');
  const wide = elf[4] === 2;
  const start = wide ? Number(elf.readBigUInt64LE(32)) : elf.readUInt32LE(28);
  const [size, count] = [elf.readUInt16LE(wide ? 54 : 42), elf.readUInt16LE(wide ? 56 : 44)];
  const number = (at) => (wide ? Number(elf.readBigUInt64LE(at)) : elf.readUInt32LE(at));
  return Array.from({ length: count }, (_, i) => start + i * size).filter((at) => elf.readUInt32LE(at) === LOAD)
    .map((at) => (wide ? { offset: number(at + 8), address: number(at + 16), align: number(at + 48) } : { offset: number(at + 4), address: number(at + 8), align: number(at + 28) }));
}

/** The smallest alignment of a library. A phone with pages of 16 KB does not load one that has less, and Google Play turns it down. */
export function alignment(elf) {
  const pieces = segments(elf);
  if (!pieces.length) throw new Error('It is a library with nothing to load.');
  return Math.min(...pieces.map(({ offset, address, align }) => ((address - offset) % PAGE ? Math.min(align, 4096) : align)));
}
