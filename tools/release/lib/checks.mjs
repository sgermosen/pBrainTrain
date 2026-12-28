// Everything that a package has to be before anybody gets it. README.md tells why each thing is looked at.
import { readFileSync } from 'node:fs';
import { basename } from 'node:path';
import { isDebugKey } from './key.mjs';

/** What every version is made with and what it has to keep. */
export const release = () => JSON.parse(readFileSync(new URL('../release.json', import.meta.url), 'utf8'));

const MB = 1024 * 1024;
const list = (names) => names.join(', ') || 'none';

/** What is new and what is gone, one name for each. */
export const difference = (found, wanted) => [...found.filter((name) => !wanted.includes(name)).map((name) => `new: ${name}`), ...wanted.filter((name) => !found.includes(name)).map((name) => `gone: ${name}`)];

/**
 * @param facts what readPackage says
 * @param wanted `id`, `certificate` (its SHA-256), what release.json holds and, if they are known, `code`, `name` and `files`
 *   (those of the game in the commit)
 * @returns {{ what: string, ok: boolean, found: string, why?: string }[]} `why` only for what fails
 */
export function judge(facts, wanted) {
  const rows = [];
  const check = (what, ok, found, why) => rows.push({ what, ok, found: String(found), ...!ok && { why } });
  const same = (what, found, names, why) => { const changes = difference(found, names); check(what, !changes.length, list(changes.length ? changes : found), why); };
  const own = (name) => (name.startsWith('.') ? wanted.id + name : name);
  const { signers: { whole, problem, certificates } } = facts;
  const [certificate] = certificates;

  check('package id', facts.id === wanted.id, facts.id, `It has to be ${wanted.id}. With another one Android installs a second app next to the first, without its progress.`);
  check('versionCode', facts.code > 0 && facts.code === (wanted.code ?? facts.code), facts.code, `It has to be ${wanted.code}.`);
  check('versionName', Boolean(facts.name) && facts.name === (wanted.name ?? facts.name), facts.name, `It has to be ${wanted.name}.`);
  check('signature', whole && certificates.length === 1, whole ? `${certificates.length === 1 ? 'one signer' : `${certificates.length} signers`}, nothing touched since` : problem.split('\n').slice(0, 3).join(' '), 'It has to be signed once, and not touched after that.');
  check('certificate', certificate?.fingerprint256 === wanted.certificate, certificate?.fingerprint256 ?? 'none', `It has to be ${wanted.certificate}. Signed with another key, it can neither update the app nor be updated.`);
  check('not the debug key', Boolean(certificate) && !isDebugKey(certificate), certificate?.subject.replaceAll('\n', ', ') ?? 'none', 'Google Play turns down the debug key of Android, and any computer has another one.');
  check('release flags', !facts.debuggable && !facts.testOnly && !facts.cleartext, [facts.debuggable && 'debuggable', facts.testOnly && 'only for tests', facts.cleartext && 'may talk without encryption'].filter(Boolean).join(', ') || 'not debuggable, not only for tests, only https', 'It was not built as a Release, or a library changed the manifest.');
  check('targetSdk', facts.targetSdk >= wanted.targetSdk, facts.targetSdk, `Google Play asks for ${wanted.targetSdk} or more.`);
  check('minSdk', facts.minSdk <= wanted.minSdk, facts.minSdk, `Until now it was ${wanted.minSdk}: whoever has an older Android would get no more updates.`);
  same('permissions', facts.permissions, wanted.permissions.map(own), 'If the change is wanted, write it in release.json, and look again at what Google Play was told about the data.');
  same('launcher', facts.launchers, [own(wanted.launcher)], 'With another name the icon disappears from the home screen of whoever updates.');
  same('processors', facts.abis, wanted.abis, 'A phone whose processor is gone gets no more updates.');
  same('required features', facts.features, wanted.features, 'A phone without a new one gets no more updates.');
  const strangers = facts.files.filter((name) => wanted.files && !wanted.files.includes(name));
  const wrong = !facts.files.includes('index.html') ? 'it is not inside' : facts.demo ? 'it carries the demo line' : strangers.length ? `files that git does not know: ${list(strangers)}` : null;
  check('the game', !wrong, wrong ?? `${facts.files.length} files, without the demo line`, 'A version for people carries the game as it is in the commit, without <meta name="demo">.');
  check('pages of 16 KB', facts.wide > 0 && !facts.narrow.length && facts.zipAligned, facts.narrow.length ? list(facts.narrow) : `${facts.wide} libraries of 64 bits aligned (of ${facts.libraries}), zipalign ${facts.zipAligned ? 'agrees' : 'does not agree'}`, 'The new phones do not start it, and Google Play turns it down.');
  check('size', facts.bytes <= wanted.megabytes * MB, `${(facts.bytes / MB).toFixed(1)} MB`, `More than ${wanted.megabytes} MB: something got in that should not. If it should, raise megabytes in release.json.`);
  return rows;
}

export const passes = (rows) => rows.every(({ ok }) => ok);

export function table({ file, sha256 }, rows) {
  const width = Math.max(...rows.map(({ what }) => what.length));
  return [basename(file), `sha256 ${sha256}`, ...rows.flatMap(({ what, ok, found, why }) => [`  ${ok ? 'ok  ' : 'FAIL'}  ${what.padEnd(width)}  ${found}`, ...why ? [`        ${' '.repeat(width)}  ${why}`] : []])].join('\n');
}
