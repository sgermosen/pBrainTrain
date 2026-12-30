// Makes a version: the APK that is sent by hand and the bundle for Google Play, out of one build and signed with the
// same key. See README.md.
//   node tools/release/build.mjs --keys <folder> --out <folder> [--code <number>] [--rehearsal]
// BRAINTRAIN_KEYS and BRAINTRAIN_RELEASES stand for the two folders. --rehearsal is to try all this out: it takes any key
// and whatever is in the tree, and what it makes is for nobody's phone.
import { existsSync, mkdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { setTimeout as pause } from 'node:timers/promises';
import { main, readOptions, Refusal } from './lib/cli.mjs';
import { judge, passes, release, table } from './lib/checks.mjs';
import { openKey, signApk, signJar } from './lib/key.mjs';
import { makeUniversal, readPackage } from './lib/package.mjs';
import { APP, changes, checkouts, commit, isDemo, isInside, PACKED, PAGE, project, questions, repositoryOf, ROOT, tracked } from './lib/project.mjs';
import { must } from './lib/run.mjs';
import { findPackageTools } from './lib/tools.mjs';
import { assertNoneLost, assertSameKey, pickCode, readVersions, writeVersions } from './lib/versions.mjs';

const USAGE = 'node tools/release/build.mjs --keys <folder> --out <folder> [--code <number>] [--rehearsal]';
const TARGET = 'net10.0-android';
const TESTS = join(ROOT, 'mobile/tests/BrainTrain.App.Core.Tests');
const CSPROJ = join(APP, 'BrainTrain.App.csproj');
/** What a build leaves behind. The next one would take from there what it believes that has not changed. */
const OUTPUTS = [APP, `${APP}.Core`].flatMap((folder) => ['bin/Release', 'obj/Release'].map((output) => join(folder, output)));

/** Windows does not let go of a folder at once: the antivirus is still reading what has just been written. */
async function patiently(work) {
  for (let left = 20; ; left--) {
    try { return work(); } catch (error) { if (!left || !['EPERM', 'EBUSY', 'EACCES', 'ENOTEMPTY'].includes(error.code)) throw error; }
    await pause(500);
  }
}
const remove = (folder) => patiently(() => rmSync(folder, { recursive: true, force: true }));

async function step(title, work) {
  process.stdout.write(`${title} … `);
  const start = Date.now();
  try {
    const said = await work();
    console.log(`${said} (${Math.round((Date.now() - start) / 1000)} s)`);
    return `${title}: ${said}`;
  } catch (error) { console.log('no'); throw error; }
}

/** Everything that stops a version before the long work starts. */
async function prepare({ keys = process.env.BRAINTRAIN_KEYS, out = process.env.BRAINTRAIN_RELEASES, code: asked, rehearsal = false }) {
  if (!keys || !out) throw new Refusal(`It needs the folder of the key and the one where the versions are kept:\n\n${USAGE}`);
  const releases = resolve(out);
  for (const checkout of await checkouts()) if (isInside(releases, checkout)) throw new Refusal(`${releases} is inside the repository, which is public. Keep the versions in a folder outside it.`);
  const repository = repositoryOf(resolve(keys));
  if (repository) throw new Refusal(`The key is inside a git repository (${repository}). Take it out of there before anything else.`);
  const bank = rehearsal ? null : await questions();
  if (isDemo(readFileSync(PAGE, 'utf8'))) throw new Refusal('game/index.html has the line <meta name="demo">: with it the game shows a pretended shop and skips days. Take it out and commit.');
  const dirty = rehearsal ? [] : await changes();
  if (dirty.length) throw new Refusal(`There are changes that are not in any commit, and a version has to be possible to make again. Commit them or undo them:\n${dirty.slice(0, 15).join('\n')}${dirty.length > 15 ? `\nand ${dirty.length - 15} more` : ''}`);
  if (!rehearsal && !(await tracked('tools/release/versions.json')).length) throw new Refusal('git does not know tools/release/versions.json, the list of the numbers that are taken. Commit it; if git does not see it, .gitignore is hiding the folder and needs the line !/tools/release/.');
  const app = project();
  const versions = readVersions();
  const code = pickCode(versions, app.code, asked);
  assertNoneLost(versions, releases);
  const tools = findPackageTools();
  const key = await openKey(resolve(keys), tools);
  if (!rehearsal) assertSameKey(versions, key.sha256);
  const mark = `${app.name}-${code}${rehearsal ? '-REHEARSAL' : ''}`;
  const title = app.title.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[^A-Za-z0-9]+/g, '-');
  return { app, code, rehearsal, tools, key, file: `${title}-${mark}`, folder: join(releases, mark), commit: await commit(), bank };
}

await main(async () => {
  const { app, code, rehearsal, tools, key, file, folder, commit: made, bank } = await prepare(readOptions({ keys: { type: 'string' }, out: { type: 'string' }, code: { type: 'string' }, rehearsal: { type: 'boolean' } }, USAGE));
  const { properties, ...kept } = release();
  console.log(`${app.title} ${app.name} (${code})${rehearsal ? ', a rehearsal' : ''}, from commit ${made.slice(0, 7)}, signed with ${key.sha256.slice(0, 23)}…\n`);

  const work = `${folder}.unfinished`;
  await remove(work);
  mkdirSync(work, { recursive: true });
  const log = join(work, 'build.log');
  const dotnet = (...args) => must('dotnet', args, { cwd: ROOT, log, env: { DOTNET_CLI_UI_LANGUAGE: 'en', DOTNET_NOLOGO: 'true' } });
  const settings = Object.entries({ ApplicationVersion: code, AndroidPackageFormats: 'aab', ...properties }).map(([name, value]) => `-p:${name}=${value}`);
  const done = [];

  for (const [title, folder] of [['Tests of these tools', 'tools/release'], ['Tests of the game', 'game']]) done.push(await step(title, async () => {
    const { out } = await must(process.execPath, ['--test', '--test-reporter=tap'], { cwd: join(ROOT, folder), log });
    return `${/^# pass (\d+)/m.exec(out)?.[1]} passed`;
  }));
  done.push(await step('Tests of the app', async () => `${/Passed:\s+(\d+)/.exec((await dotnet('test', TESTS, '-nodeReuse:false')).out)?.[1]} passed`));
  done.push(await step('Build', async () => {
    for (const output of OUTPUTS) await remove(output);
    await dotnet('publish', CSPROJ, '-f', TARGET, '-c', 'Release', '-nodeReuse:false', ...settings);
    return 'done';
  }));

  // .NET could sign too, but it makes the APK with bundletool, and gives it the password on its command line.
  const [bundle, apk] = [join(work, 'signed.aab'), join(work, 'signed.apk')];
  await step('Signature', async () => {
    await signJar(key, join(APP, `bin/Release/${TARGET}/${app.id}.aab`), bundle, tools);
    await signApk(key, await makeUniversal(bundle, join(work, 'universal'), tools), apk, tools);
    await remove(join(work, 'universal'));
    return 'done';
  });

  const useless = `What was built is in ${work}, and it is for nobody.`;
  const tables = [];
  const sums = {};
  await step('Checks', async () => {
    const files = rehearsal ? undefined : [...await tracked('game'), PACKED].map((name) => name.replace(/^game\//, ''));
    for (const one of [apk, bundle]) {
      const facts = await readPackage(one, tools);
      const rows = judge(facts, { ...kept, id: app.id, code, name: app.name, certificate: key.sha256, files });
      sums[facts.kind] = facts.sha256;
      tables.push(table({ ...facts, file: `${file}.${facts.kind}` }, rows));
      if (!passes(rows)) throw new Refusal(`This cannot go out. ${useless}\n\n${tables.at(-1)}`);
    }
    return 'all of them pass';
  });
  if (!rehearsal && ((await commit()) !== made || (await changes()).length || (await questions()) !== bank)) throw new Refusal(`The repository changed while the version was being built, so nobody knows what is inside. Start again, with nobody touching it. ${useless}`);

  const version = { code, name: app.name, commit: made, questions: bank, date: new Date().toLocaleDateString('sv'), certificate: key.sha256, ...sums };
  const what = rehearsal ? `A REHEARSAL, for nobody's phone. From commit ${made}${(await changes()).length ? ' and what was changed after it' : ''}.` : JSON.stringify(version);
  writeFileSync(join(work, 'checks.txt'), `${what}\n\n${done.join('\n')}\n\n${tables.join('\n\n')}\n`);
  writeFileSync(join(work, 'sha256.txt'), Object.entries(sums).map(([kind, sum]) => `${sum} *${file}.${kind}\n`).join(''));
  await patiently(() => renameSync(apk, join(work, `${file}.apk`)));
  await patiently(() => renameSync(bundle, join(work, `${file}.aab`)));
  if (rehearsal) await remove(folder);
  await patiently(() => renameSync(work, folder));
  if (!rehearsal) writeVersions([...readVersions(), version]);
  for (const output of OUTPUTS) await remove(output);

  console.log(`\n${tables.join('\n\n')}\n\n  ${join(folder, `${file}.apk`)}\n  ${join(folder, `${file}.aab`)}\n`);
  console.log(rehearsal ? 'This is a rehearsal. Nobody gets these files.' : `The first one is to send by hand, the second one for Google Play.\nCommit tools/release/versions.json now: that line keeps number ${code} from being used again.`);
});
