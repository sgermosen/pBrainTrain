// The versions made until now (versions.json): the ones that somebody may have in their phone.
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { Refusal } from './cli.mjs';

const FILE = fileURLToPath(new URL('../versions.json', import.meta.url));

/** The highest that Google Play takes. */
const HIGHEST = 2_100_000_000;

export function readVersions(file = FILE) {
  let versions;
  try { versions = JSON.parse(readFileSync(file, 'utf8')); } catch (error) { throw new Refusal(`${file} cannot be read (${error.message}). Bring it back from git: without it nobody knows which numbers are taken.`); }
  if (!Array.isArray(versions) || versions.some((version) => !Number.isInteger(version?.code))) throw new Refusal(`${file} is not a list of versions. Bring it back from git.`);
  return versions;
}

/** One line for each version, so that a change shows only the new one. */
export function writeVersions(versions, file = FILE) {
  writeFileSync(file, versions.length ? `[\n${versions.map((version) => `  ${JSON.stringify(version)}`).join(',\n')}\n]\n` : '[]\n');
}

const last = (versions) => Math.max(0, ...versions.map(({ code }) => code));

/** Android takes for an update only what has a higher versionCode than what it has. @param floor the one of the csproj */
export function pickCode(versions, floor, asked) {
  if (asked === undefined) return Math.max(last(versions) + 1, floor);
  const code = Number(asked);
  if (!/^[1-9]\d*$/.test(asked) || code > HIGHEST) throw new Refusal(`--code has to be a whole number from 1 to ${HIGHEST}, and it says ${asked}.`);
  if (code <= last(versions)) throw new Refusal(`There is already a version ${last(versions)}: whoever has it would never get number ${code}. Leave --code out, or give it ${last(versions) + 1} or more.`);
  return code;
}

export function assertSameKey(versions, sha256) {
  const other = versions.find((version) => version.certificate !== sha256);
  if (other) throw new Refusal(`Version ${other.code} is signed with the certificate ${other.certificate}, and this key has ${sha256}. Whoever has that version could never update. Give --keys the folder of the key of the app.`);
}

/** A version that was made and whose line got lost: its number may be in somebody's phone. */
export function assertNoneLost(versions, folder) {
  const made = existsSync(folder) ? readdirSync(folder).map((name) => Number(/-(\d+)$/.exec(name)?.[1] ?? 0)) : [];
  const lost = made.filter((code) => code > last(versions));
  if (lost.length) throw new Refusal(`${folder} has a version ${Math.max(...lost)} that versions.json does not know. Put its line back (it is at the top of its checks.txt) and commit it.`);
}
