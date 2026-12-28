import assert from 'node:assert/strict';
import { X509Certificate } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { judge, passes, release, table } from '../lib/checks.mjs';

const ID = 'com.example.train';
/** Two certificates without their keys, which nobody has. The second one is called like the one of the debug key of Android. */
const [ours, debug] = Object.values(JSON.parse(readFileSync(new URL('./certificates.json', import.meta.url), 'utf8'))).map((pem) => new X509Certificate(pem));
const wanted = {
  id: ID, code: 7, name: '1.2.0', certificate: ours.fingerprint256, launcher: '.MainActivity', permissions: ['.OWN', 'android.permission.INTERNET'],
  features: ['android.hardware.faketouch'], abis: ['arm64-v8a', 'x86_64'], minSdk: 24, targetSdk: 36, megabytes: 1,
};
const good = {
  file: '/somewhere/Train.apk', sha256: 'abc', bytes: 1024 * 1024, id: ID, code: 7, name: '1.2.0', minSdk: 24, targetSdk: 36, permissions: [`${ID}.OWN`, 'android.permission.INTERNET'].sort(),
  features: ['android.hardware.faketouch'], abis: ['arm64-v8a', 'x86_64'], launchers: [`${ID}.MainActivity`], debuggable: false, testOnly: false, cleartext: false, zipAligned: true,
  files: ['index.html', 'js/main.js'], demo: false, libraries: 3, wide: 2, narrow: [], signers: { whole: true, problem: '', certificates: [ours] },
};
const failing = (change) => judge({ ...good, ...change }, wanted).filter(({ ok }) => !ok).map(({ what }) => what);

test('a package that is all right passes, whatever is not known of its version', () => {
  assert.ok(passes(judge(good, wanted)));
  assert.ok(passes(judge(good, { ...wanted, code: undefined, name: undefined })));
  assert.ok(passes(judge({ ...good, targetSdk: 37, minSdk: 23 }, wanted)), 'what reaches more phones is no harm');
});

test('each thing that is wrong is told by its own name', () => {
  const signed = (certificates, whole = true) => ({ signers: { whole, problem: whole ? '' : 'DOES NOT VERIFY', certificates } });
  for (const [what, change] of [
    ['package id', { id: 'com.example.other', permissions: good.permissions, launchers: good.launchers }], ['versionCode', { code: 6 }], ['versionCode', { code: NaN }], ['versionName', { name: '1.1.0' }],
    ['signature', signed([ours], false)], ['signature', signed([ours, ours])], ['release flags', { debuggable: true }], ['release flags', { testOnly: true }], ['release flags', { cleartext: true }],
    ['targetSdk', { targetSdk: 35 }], ['minSdk', { minSdk: 26 }], ['permissions', { permissions: [...good.permissions, 'android.permission.CAMERA'] }], ['permissions', { permissions: ['android.permission.INTERNET'] }],
    ['launcher', { launchers: ['crc64.MainActivity'] }], ['launcher', { launchers: [] }], ['launcher', { launchers: [...good.launchers, `${ID}.Second`] }], ['processors', { abis: ['arm64-v8a'] }],
    ['required features', { features: [...good.features, 'android.hardware.camera'] }], ['the game', { files: ['js/main.js'] }], ['the game', { demo: true }],
    ['pages of 16 KB', { narrow: ['lib/arm64-v8a/liba.so'] }], ['pages of 16 KB', { zipAligned: false }], ['pages of 16 KB', { wide: 0 }], ['size', { bytes: 1024 * 1024 + 1 }],
  ]) assert.deepEqual(failing(change), [what], JSON.stringify(change));
  assert.deepEqual(failing(signed([debug])), ['certificate', 'not the debug key']);
  assert.deepEqual(failing(signed([])), ['signature', 'certificate', 'not the debug key']);
});

test('the game that goes out is the one of the commit', () => {
  const files = ['index.html', 'js/main.js', 'test/main.test.js'];
  assert.ok(passes(judge(good, { ...wanted, files })), 'what only the development needs stays out');
  const row = judge({ ...good, files: [...good.files, '.env'] }, { ...wanted, files }).find(({ what }) => what === 'the game');
  assert.deepEqual([row.ok, row.found], [false, 'files that git does not know: .env']);
});

test('what sneaks in is named, and what fails says why it matters', () => {
  const rows = judge({ ...good, permissions: ['android.permission.CAMERA', 'android.permission.INTERNET'] }, wanted);
  const row = rows.find(({ what }) => what === 'permissions');
  assert.equal(row.found, `new: android.permission.CAMERA, gone: ${ID}.OWN`);
  assert.match(row.why, /release\.json/);
  const text = table(good, rows);
  assert.match(text, /^Train\.apk\nsha256 abc\n/);
  assert.equal(text.match(/^ {2}FAIL /gm).length, 1);
  assert.equal(text.match(/^ {2}ok /gm).length, rows.length - 1);
});

test('release.json says all that a package is compared with', () => {
  const { properties, ...kept } = release();
  assert.deepEqual(Object.keys(kept).sort(), Object.keys(wanted).filter((name) => !['id', 'code', 'name', 'certificate'].includes(name)).sort());
  for (const names of [kept.permissions, kept.features, kept.abis]) assert.deepEqual(names, [...new Set(names)].sort());
  for (const [name, value] of Object.entries(properties)) assert.ok(/^\w+$/.test(name) && typeof value === 'string', `${name} goes to dotnet as -p:${name}=${value}`);
});
