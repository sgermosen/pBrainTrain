// What the tools of this folder share on the command line.
import { parseArgs } from 'node:util';

/** Something that whoever runs the tool has to put right. It is told in a sentence, without a stack. */
export class Refusal extends Error {}

/**
 * The options of a tool. One that does not exist is refused: a mistyped --rehearsal must not make a real version.
 * @param files whether the tool also takes names of files, without an option before them
 */
export function readOptions(options, usage, { files = false } = {}) {
  try {
    const { values, positionals } = parseArgs({ options, strict: true, allowPositionals: files });
    return { ...values, files: positionals };
  } catch (error) { throw new Refusal(`${error.message}\n\n${usage}`); }
}

export async function main(work) {
  try { await work(); } catch (error) {
    console.error(error instanceof Refusal ? `\nSTOP: ${error.message}` : error);
    process.exitCode = 1;
  }
}
