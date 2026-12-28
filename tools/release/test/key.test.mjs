import assert from 'node:assert/strict';
import { X509Certificate } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { inspect } from 'node:util';
import { Refusal } from '../lib/cli.mjs';
import { createKey, openKey } from '../lib/key.mjs';

/** Two certificates without their keys, which nobody has. The second one is called like the one of the debug key of Android. */
const [ours, debug] = Object.values(JSON.parse(readFileSync(new URL('./certificates.json', import.meta.url), 'utf8'))).map((pem) => new X509Certificate(pem));
const SECRET = 'a-password-that-nobody-uses';
/** A folder of keys. @param certificate the one that its .env speaks of */
function keys(certificate = ours, env = {}) {
  const folder = mkdtempSync(join(tmpdir(), 'keys-'));
  const lines = { ANDROID_KEYSTORE: 'train.p12', ANDROID_KEY_ALIAS: 'train', ANDROID_KEYSTORE_PASSWORD: SECRET, ANDROID_KEY_SHA256: certificate.fingerprint256, ...env };
  writeFileSync(join(folder, '.env'), Object.entries(lines).map(([name, value]) => `${name}=${value}\n`).join(''));
  writeFileSync(join(folder, 'train.p12'), 'not opened here');
  return folder;
}
const open = (folder, certificate = ours) => openKey(folder, {}, async () => certificate);
const refused = (pattern) => (error) => error instanceof Refusal && pattern.test(error.message) && !error.message.includes(SECRET);

test('the key opens when it is the one that its .env speaks of, and it never shows its password', async () => {
  const folder = keys(ours, { ANDROID_KEY_SHA256: ours.fingerprint256.toLowerCase() });
  const key = await open(folder);
  assert.equal(key.sha256, ours.fingerprint256);
  assert.equal(key.store, join(folder, 'train.p12'));
  assert.equal(key.secret.ANDROID_KEYSTORE_PASSWORD, SECRET);
  assert.ok(![inspect(key), JSON.stringify(key), String(Object.values({ ...key }))].some((text) => text.includes(SECRET)));
});

test('any other key is refused, and so is the debug one', async () => {
  await assert.rejects(open(keys(ours), debug), refused(/is not the key that .* expects/));
  await assert.rejects(open(keys(debug), debug), refused(/is the debug key of Android/));
});

test('a key that is not whole says what is missing', async () => {
  await assert.rejects(open(mkdtempSync(join(tmpdir(), 'keys-'))), refused(/it has no \.env/));
  await assert.rejects(open(keys(ours, { ANDROID_KEY_ALIAS: '', ANDROID_KEY_SHA256: '' })), refused(/does not say ANDROID_KEY_ALIAS, ANDROID_KEY_SHA256\./));
  await assert.rejects(open(keys(ours, { ANDROID_KEYSTORE: 'gone.p12' })), refused(/The keystore is not there/));
  // The program that should read it ends badly.
  await assert.rejects(openKey(keys(), { keytool: process.execPath }), refused(/does not open/));
});

test('an app never gets a second key', async () => {
  const fail = () => assert.fail('nothing should have started');
  const make = (folder) => createKey(folder, { id: 'com.example.train', owner: 'Somebody' }, new Proxy({}, { get: fail }));
  for (const name of ['old.p12', 'old.PFX', 'old.jks', 'old.keystore']) {
    const folder = mkdtempSync(join(tmpdir(), 'keys-'));
    writeFileSync(join(folder, name), '');
    await assert.rejects(make(folder), refused(/There is a keystore in/), name);
    assert.deepEqual(readdirSync(folder), [name]);
  }
  const folder = mkdtempSync(join(tmpdir(), 'keys-'));
  writeFileSync(join(folder, '.env'), 'OTHER=1\nANDROID_KEY_SHA256=AA\n');
  await assert.rejects(make(folder), refused(/speaks of a key already \(ANDROID_KEY_SHA256\)/));
  await assert.rejects(make(join(folder, 'one', 'two')), refused(/does not exist/));
});

test('a key that does not come out leaves the folder as it was', async () => {
  const folder = join(mkdtempSync(join(tmpdir(), 'keys-')), 'train');
  mkdirSync(folder);
  const before = { '.env': 'OTHER="1 2"\r\nLAST=á', 'LEEME.txt': 'Lo que ya había.' };
  for (const [name, content] of Object.entries(before)) writeFileSync(join(folder, name), content);
  await assert.rejects(createKey(folder, { id: 'com.example.train', owner: 'Somebody' }, { keytool: process.execPath }), refused(/keytool did not make the key/));
  assert.deepEqual(Object.fromEntries(readdirSync(folder).map((name) => [name, readFileSync(join(folder, name), 'utf8')])), before);
  assert.ok(!existsSync(join(folder, 'train_llave-de-firma-android.p12')));
});
