import assert from 'node:assert/strict';
import { constants, createCipheriv, generateKeyPairSync, publicEncrypt, randomBytes } from 'node:crypto';
import { mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { Refusal } from '../lib/cli.mjs';
import { assertPepk, decrypt, readPem } from '../lib/pepk.mjs';

const at = (name, content) => { const file = join(mkdtempSync(join(tmpdir(), 'pepk-')), name); writeFileSync(file, content); return file; };
const pair = (type = 'rsa', options = { modulusLength: 2048 }) => generateKeyPairSync(type, options);
const pem = (key) => key.export({ type: key.type === 'public' ? 'spki' : 'pkcs8', format: 'pem' });

test('it opens a key as Google does, and only who it was made for can', () => {
  const [app, google, other] = [pair(), pair(), pair()];
  const wrapping = randomBytes(32);
  const wrap = createCipheriv('id-aes256-wrap-pad', wrapping, Buffer.from('A65959A6', 'hex'));
  const encrypted = Buffer.concat([publicEncrypt({ key: google.publicKey, padding: constants.RSA_PKCS1_OAEP_PADDING, oaepHash: 'sha1' }, wrapping), wrap.update(app.privateKey.export({ type: 'pkcs8', format: 'der' })), wrap.final()]);
  assert.ok(decrypt(encrypted, google.privateKey).equals(app.privateKey));
  assert.throws(() => decrypt(encrypted, other.privateKey));
  encrypted[encrypted.length - 1] ^= 1;
  assert.throws(() => decrypt(encrypted, google.privateKey));
});

test('the key goes out only for the PEM of Google Play', () => {
  const { publicKey, privateKey } = pair();
  assert.equal(readPem(at('encryption_public_key.pem', pem(publicKey))).asymmetricKeyDetails.modulusLength, 2048);
  for (const wrong of [pem(privateKey), pem(pair('ec', { namedCurve: 'P-256' }).publicKey), 'hello', '']) assert.throws(() => readPem(at('wrong.pem', wrong)), Refusal);
  assert.throws(() => readPem('nowhere.pem'), /does not exist/);
});

test('the password goes only to the program of Google Play', () => {
  assert.throws(() => assertPepk(at('pepk.jar', 'hello')), /is not the pepk\.jar of Google Play/);
  assert.throws(() => assertPepk('nowhere.jar'), /does not exist/);
});
