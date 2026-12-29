// Proves on a device that whoever has the APK sent by hand can take the next version from Google Play, and keeps the
// progress. See README.md.
//   node tools/release/rehearse.mjs --serial <emulator-5554> --apk <the one sent by hand> --aab <the next version> --keys <folder>
//     --out <folder>   where the pictures and the result go; without it, next to the bundle
//     --keep           leaves the app on the device at the end
//     --uninstall      the app is there already: take it away with its progress
//     --real-phone     it is not an emulator, and I know what this does to it
import { existsSync, mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { Socket } from 'node:net';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { createInterface } from 'node:readline';
import { setTimeout as pause } from 'node:timers/promises';
import { isDeepStrictEqual } from 'node:util';
import { difference } from './lib/checks.mjs';
import { main, readOptions, Refusal } from './lib/cli.mjs';
import { Device } from './lib/device.mjs';
import { createKey, openKey, signApk } from './lib/key.mjs';
import { makeSplits, makeUniversal, readApkSigners, readPackage } from './lib/package.mjs';
import { asIfToday, lost, player } from './lib/progress.mjs';
import { project } from './lib/project.mjs';
import { findAdb, findPackageTools } from './lib/tools.mjs';

const USAGE = 'node tools/release/rehearse.mjs --serial <emulator-5554> --apk <the one sent by hand> --aab <the next version> --keys <folder> [--out <folder>] [--keep] [--uninstall] [--real-phone]';
const STORE = 'com.android.vending';

const said = [];
let failed = false;
const say = (line) => { said.push(line); console.log(line); };
const check = (what, ok, found) => { say(`  ${ok ? 'ok  ' : 'FAIL'}  ${what}: ${found}`); failed ||= !ok; return ok; };
const skip = (what, why) => say(`  --    ${what}: not looked at, ${why}`);
/** Without this, what comes after means nothing. */
const must = (what, ok, found) => { if (!check(what, ok, found)) throw new Refusal('The rehearsal ends here. The device stays as it is, so that you can look at it.'); };

async function prepare({ serial, apk, aab, keys = process.env.BRAINTRAIN_KEYS, uninstall, 'real-phone': real }) {
  if (!serial || !apk || !aab || !keys) throw new Refusal(`It needs a device, the two packages and the folder of the key:\n\n${USAGE}`);
  if (!/^emulator-\d+$/.test(serial) && !real) throw new Refusal(`${serial} is not an emulator. This installs and uninstalls the app, and what somebody plays there goes away with it. If that is what you want, add --real-phone.`);
  for (const file of [apk, aab]) if (!existsSync(file)) throw new Refusal(`${resolve(file)} does not exist.`);
  const tools = findPackageTools();
  const phone = new Device(findAdb(), serial);
  const { id } = project();
  if ((await phone.run('get-state')).out.trim() !== 'device') throw new Refusal(`adb does not see ${serial}. Start it, or look for its name with: adb devices`);
  const there = (await phone.paths(id)).length > 0;
  if (there && !uninstall) throw new Refusal(`${serial} has the app already, and a rehearsal starts without it. Taking it away erases the progress that it holds: if nobody needs it, add --uninstall.`);
  const root = await phone.hasRoot();
  // A terminal and a pipe are sockets here, and what cannot answer (nothing, or a file) is not.
  if (!root && !(process.stdin instanceof Socket)) throw new Refusal(`${serial} lets nobody write in the files of an app, so somebody has to play in the middle of the rehearsal and press Enter. Run it in a terminal, or on an emulator without Google Play.`);

  const key = await openKey(resolve(keys), tools);
  const [hand, next] = [await readPackage(resolve(apk), tools), await readPackage(resolve(aab), tools)];
  if (hand.kind !== 'apk' || next.kind !== 'aab') throw new Refusal('--apk is the package that is sent by hand, and --aab the bundle that goes to Google Play.');
  for (const one of [hand, next]) {
    if (one.id !== id) throw new Refusal(`${basename(one.file)} is ${one.id}, and this app is ${id}.`);
    if (one.signers.certificates[0]?.fingerprint256 !== key.sha256) throw new Refusal(`${basename(one.file)} is not signed with the key of ${keys}. Google Play signs the update with that key, so whoever has another one gets nothing.`);
  }
  if (next.code <= hand.code) throw new Refusal(`The next version is number ${next.code} and the one sent by hand is ${hand.code}: it has to be higher. Make one with build.mjs --rehearsal --code ${hand.code + 1}.`);
  return { phone, id, there, root, key, hand, next, tools };
}

/** What is wrong is always the same thing: another key, with everything else in its place. */
async function makeForeign(next, id, folder, tools) {
  const stranger = await createKey(join(folder, 'stranger'), { id, owner: 'Somebody Else', bits: 2048 }, tools);
  const apk = join(folder, 'foreign.apk');
  await signApk(stranger, await makeUniversal(next.file, join(folder, 'universal'), tools), apk, tools);
  return apk;
}

async function rehearse({ phone, id, there, root, key, hand, next, tools }, folder, out) {
  const files = `/data/user/0/${id}/files/progress`;
  // An update that erased them leaves nothing to read, and that has to be told as what it is.
  const sums = () => phone.root(`sha256sum ${files}/* 2>/dev/null || true`);
  const progress = async () => JSON.parse(await phone.root(`cat ${files}/progress.json 2>/dev/null || echo {}`));
  const certificate = async () => {
    const copy = join(folder, 'installed.apk');
    await phone.pull((await phone.paths(id)).find((path) => path.endsWith('/base.apk')), copy);
    return (await readApkSigners(copy, tools)).certificates[0].fingerprint256;
  };

  // Everything that takes long, before touching the device.
  const pieces = [];
  for (const piece of await makeSplits(next.file, join(folder, 'pieces'), await phone.spec(), tools)) {
    pieces.push(join(folder, basename(piece)));
    await signApk(key, piece, pieces.at(-1), tools);
  }
  const foreign = await makeForeign(next, id, folder, tools);

  say('\nThe APK sent by hand');
  if (there) await phone.uninstall(id);
  const first = await phone.install([hand.file]);
  must('it installs', first === 'Success', `${first}, ${basename(hand.file)}`);
  const before = { ...await phone.installed(id), icon: await phone.launcher(id), certificate: await certificate() };
  check('version and certificate', before.code === hand.code && before.certificate === key.sha256, `${before.name} (${before.code}), ${before.certificate.slice(0, 23)}…`);
  await phone.open(id);
  let isWhole;
  if (root) {
    // The game writes its first progress when it goes to the back.
    await phone.shell('input keyevent HOME');
    must('it writes its first progress', await phone.appears(`${files}/progress.json`), 'progress.json');
    await phone.close(id);
    const known = asIfToday(player(), await phone.shell('date +%F'));
    const text = join(folder, 'progress.json');
    writeFileSync(text, JSON.stringify(known));
    await phone.write(text, `${files}/progress.json`);
    // One that was cut while it was being written would win over it.
    await phone.root(`rm -f ${files}/progress.new.json`);
    await phone.open(id);
    isWhole = (labels) => labels.some((label) => label.startsWith(`${known.coins} `));
  } else {
    console.log('  Play a station on the phone, go back to the map, and press Enter here.');
    const terminal = createInterface({ input: process.stdin });
    const played = await new Promise((done) => { terminal.once('line', () => done(true)).once('close', () => done(false)); });
    terminal.close();
    if (!played) throw new Refusal('Nobody pressed Enter, so there is no progress to look after. The app stays on the phone.');
  }
  // The window says its title before the game says anything.
  isWhole ??= (labels) => labels.length > 1;
  const shown = await phone.labels(id, isWhole);
  await phone.picture(id, join(out, 'before.png'));
  must('the game shows the progress', isWhole(shown), shown.join(' | ') || 'nothing');
  await phone.close(id);
  const [kept, sum] = root ? [await progress(), await sums()] : [];

  say('\nThe update, as Google Play delivers it');
  const from = (await phone.paths(STORE)).length ? ['-i', STORE] : [];
  const answer = await phone.install(pieces, '-r', ...from);
  must('Android takes it, over the one that was there', answer === 'Success', `${answer}, ${pieces.map((piece) => basename(piece)).join(', ')}`);
  const after = { ...await phone.installed(id), icon: await phone.launcher(id), certificate: await certificate() };
  check('new version', after.code === next.code, `from ${before.code} to ${after.code}, installed by ${after.installer}`);
  check('same certificate', after.certificate === before.certificate, `${after.certificate.slice(0, 23)}…`);
  check('it is the same installation', after.first === before.first && after.last !== before.last, `first installed ${after.first}, updated ${after.last}`);
  check('same icon', after.icon === before.icon, after.icon);
  if (root) { const found = await sums(); check('the progress on the disk was not touched', found === sum, found ? `${found.split('\n').length} files, ${found.slice(0, 16)}…` : 'it is gone'); } else skip('the progress on the disk', 'the phone lets nobody see it');
  const since = await phone.open(id);
  const pid = await phone.pid(id);
  const now = await phone.labels(id, isWhole);
  // Another version may have other words on its map: where the progress is known, its coins are what has to be there.
  const same = isDeepStrictEqual(now, shown);
  check('the game shows the progress', same || (root && isWhole(now)), same ? `the same ${now.length} things on the map` : `the map says something else, ${difference(now, shown).join(' | ') || 'in another order'}`);
  await phone.picture(id, join(out, 'after.png'));
  await pause(10_000);
  const end = await phone.endOf(id, since);
  check('it stays open', pid && (await phone.pid(id)) === pid && !end, `process ${pid}${end && `, and then: ${end}`}`);
  await phone.close(id);
  if (root) { const gone = lost(kept, await progress()); check('the progress is the same after opening it', !gone.length, gone.length ? `changed: ${gone.join(', ')}` : `the ${Object.keys(kept).length - 1} fields, ${kept.coins} coins`); }

  say('\nWhat Android has to refuse');
  const last = root ? await sums() : null;
  const [other, older] = [await phone.install([foreign], '-r'), await phone.install([hand.file], '-r')];
  check('the same version, signed with another key', other === 'INSTALL_FAILED_UPDATE_INCOMPATIBLE', other);
  check('the version of before', older === 'INSTALL_FAILED_VERSION_DOWNGRADE', older);
  const still = await phone.installed(id);
  check('nothing changed', still.code === after.code && still.last === after.last && (!root || (await sums()) === last), `version ${still.code}, updated ${still.last}${root ? ', the same progress on the disk' : ''}`);

  say('\nWhat Android asks an app that is slow to answer (kill -3)');
  if (root) {
    const start = await phone.open(id);
    const asked = await phone.pid(id);
    for (let times = 0; times < 10; times++) { await phone.root(`kill -3 ${asked}`); await pause(3000); }
    const now = await phone.pid(id);
    check('ten times, and the app is still open', now === asked, `process ${asked}, then ${now || `none: ${await phone.endOf(id, start)}`}`);
    await phone.close(id);
  } else skip('ten times in a row', 'the phone lets nobody ask');
}

await main(async () => {
  const text = { type: 'string' };
  const flag = { type: 'boolean' };
  const options = readOptions({ serial: text, apk: text, aab: text, keys: text, out: text, keep: flag, uninstall: flag, 'real-phone': flag }, USAGE);
  const plan = await prepare(options);
  const { phone, id, hand, next } = plan;
  const out = resolve(options.out ?? join(dirname(next.file), 'rehearsal'));
  mkdirSync(out, { recursive: true });
  const folder = mkdtempSync(join(tmpdir(), 'rehearsal-'));
  const starts = await phone.starts();
  say(`${id}: from ${hand.name} (${hand.code}) to ${next.name} (${next.code})`);
  say(`${phone.serial}, ${await phone.describe()}`);
  for (const { file, sha256 } of [hand, next]) say(`${sha256} *${basename(file)}`);
  try {
    await rehearse(plan, folder, out);
    if (!options.keep) await phone.uninstall(id);
  } catch (error) { failed = true; throw error; } finally {
    if (failed && (await phone.starts().catch(() => starts)) !== starts) say('\nAndroid itself fell and started again in the middle, so this says nothing about the version: do it again. An emulator does that when the computer is too busy.');
    say(failed ? '\nIT FAILED' : '\nAll of it went well');
    writeFileSync(join(out, 'rehearsal.txt'), `${new Date().toLocaleString('sv')}\n${said.join('\n')}\n`);
    rmSync(folder, { recursive: true, force: true });
    if (failed) process.exitCode = 1;
  }
  console.log(`This, and the two pictures (before.png and after.png have to show the same), are in ${out}${options.keep ? `\nThe app stays on ${phone.serial}.` : ''}`);
});
