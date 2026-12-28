// What an APK or a bundle is, read with the tools of Android.
import { createHash } from 'node:crypto';
import { mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { extname, join } from 'node:path';
import { alignment, PAGE } from './elf.mjs';
import { certificatesIn, readJarSigners } from './key.mjs';
import { isDemo } from './project.mjs';
import { must, run } from './run.mjs';
import { openZip } from './zip.mjs';

export const sha256 = (file) => createHash('sha256').update(readFileSync(file)).digest('hex');

/** Out of `aapt2 dump badging`: what Android and Google Play understand of the manifest. */
export function readBadging(text) {
  const one = (pattern) => pattern.exec(text)?.[1];
  const all = (pattern) => [...new Set([...text.matchAll(pattern)].map(([, name, more]) => `${name}${more?.replaceAll("'", '') ?? ''}`))].sort();
  return {
    id: one(/^package: name='([^']*)'/m),
    code: Number(one(/^package: .*\bversionCode='(\d*)'/m)),
    name: one(/^package: .*\bversionName='([^']*)'/m),
    minSdk: Number(one(/^(?:minSdkVersion|sdkVersion):'(\d+)'/m)),
    targetSdk: Number(one(/^targetSdkVersion:'(\d+)'/m)),
    permissions: all(/^uses-permission(?:-sdk-23)?: name='([^']*)'(.*)$/gm),
    features: all(/^\s+uses-(?:implied-)?feature: name='([^']*)'/gm),
    abis: [...(one(/^native-code: (.*)$/m) ?? '').matchAll(/'([^']+)'/g)].map(([, abi]) => abi).sort(),
  };
}

/** Out of `aapt2 dump xmltree`: the elements of a manifest, each with its attributes and what it holds. */
export function readTree(text) {
  const open = [{ depth: -1, attributes: {}, children: [] }];
  for (const line of text.split(/\r?\n/)) {
    const [, space, kind, rest] = /^(\s*)([EA]): (.*)$/.exec(line) ?? [];
    if (kind === 'E') {
      while (open.at(-1).depth >= space.length) open.pop();
      const element = { depth: space.length, name: rest.replace(/ \(line=\d+\)$/, ''), attributes: {}, children: [] };
      open.at(-1).children.push(element);
      open.push(element);
    } else if (kind === 'A') {
      const [, name, value] = /^(?:http\S*\/android:)?([\w:]+)(?:\(0x[0-9a-f]+\))?=(.*)$/.exec(rest) ?? [];
      if (name) open.at(-1).attributes[name] = /^"(.*)" \(Raw: ".*"\)$/.exec(value)?.[1] ?? value;
    }
  }
  return open[0].children[0];
}

const holds = ({ children }, kind, name) => children.some((child) => child.name === kind && child.attributes.name === name);
const opensFromHome = ({ children }) => children.some((filter) => filter.name === 'intent-filter' && holds(filter, 'action', 'android.intent.action.MAIN') && holds(filter, 'category', 'android.intent.category.LAUNCHER'));

/** What the manifest allows, and every icon that it puts on the home screen. */
export function readManifest(tree) {
  const app = tree.children.find(({ name }) => name === 'application');
  const { debuggable, testOnly, usesCleartextTraffic, networkSecurityConfig } = app.attributes;
  return {
    launchers: app.children.filter((one) => /^activity(-alias)?$/.test(one.name) && one.attributes.enabled !== 'false' && opensFromHome(one)).map(({ attributes }) => attributes.name),
    debuggable: debuggable === 'true',
    testOnly: testOnly !== undefined && testOnly !== 'false',
    // Another file could allow it address by address, and this check does not read it.
    cleartext: (usesCleartextTraffic !== undefined && usesCleartextTraffic !== 'false') || networkSecurityConfig !== undefined,
  };
}

/** bundletool wants passwords on its command line, so it never gets the key: whoever calls it signs what comes out. */
const split = (bundle, folder, { java, bundletool, aapt2 }, ...options) => must(java, ['-jar', bundletool, 'build-apks', `--bundle=${bundle}`, `--output=${folder}`, '--output-format=directory', `--aapt2=${aapt2}`, ...options]);

/** The APK with everything that a bundle gives, for any phone. */
export async function makeUniversal(bundle, folder, tools) {
  await split(bundle, folder, tools, '--mode=universal');
  return join(folder, 'universal.apk');
}

/** The APKs that Google Play sends to one phone. @param spec what Device.spec() says of it */
export async function makeSplits(bundle, folder, spec, tools) {
  const file = `${folder}.json`;
  writeFileSync(file, JSON.stringify(spec));
  await split(bundle, folder, tools, `--device-spec=${file}`);
  return readdirSync(join(folder, 'splits')).map((name) => join(folder, 'splits', name));
}

/** @param prefix where a bundle keeps what an APK has at its root */
function readInside(file, prefix) {
  const zip = openZip(file);
  const game = `${prefix}assets/game/`;
  const files = [...zip.entries.keys()].filter((name) => name.startsWith(game)).map((name) => name.slice(game.length));
  const libraries = [...zip.entries.keys()].filter((name) => name.startsWith(`${prefix}lib/`) && name.endsWith('.so'));
  const wide = libraries.filter((name) => /\/(arm64-v8a|x86_64)\/[^/]+$/.test(name));
  return {
    files, demo: files.includes('index.html') && isDemo(zip.read(`${game}index.html`).toString('utf8')),
    libraries: libraries.length, wide: wide.length, narrow: wide.filter((name) => alignment(zip.read(name)) % PAGE !== 0).map((name) => name.slice(prefix.length)),
  };
}

async function readApk(file, tools) {
  const [badging, tree, aligned] = await Promise.all([
    must(tools.aapt2, ['dump', 'badging', file]), must(tools.aapt2, ['dump', 'xmltree', '--file', 'AndroidManifest.xml', file]), run(tools.zipalign, ['-c', '-P', '16', '4', file]),
  ]);
  return { ...readBadging(badging.out), ...readManifest(readTree(tree.out)), zipAligned: aligned.code === 0 };
}

export async function readApkSigners(file, { java, apksigner }) {
  const { code, out, err } = await run(java, ['-jar', apksigner, 'verify', '--print-certs-pem', file]);
  return { whole: code === 0, problem: `${out}${err}`.trim(), certificates: certificatesIn(out) };
}

/** Everything that is known of a package. Of a bundle, also what Google Play would make with it. */
export async function readPackage(file, tools) {
  const common = { file, bytes: readFileSync(file).length, sha256: sha256(file) };
  if (extname(file) !== '.aab') return { ...common, kind: 'apk', ...await readApk(file, tools), ...readInside(file, ''), signers: await readApkSigners(file, tools) };
  const folder = mkdtempSync(join(tmpdir(), 'bundle-'));
  try {
    return { ...common, kind: 'aab', ...await readApk(await makeUniversal(file, folder, tools), tools), ...readInside(file, 'base/'), signers: await readJarSigners(file, tools) };
  } finally { rmSync(folder, { recursive: true, force: true }); }
}
