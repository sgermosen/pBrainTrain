// What pepk makes for Google Play: a zip with the certificate and the private key, encrypted for one reader.
import { createDecipheriv, createPrivateKey, createPublicKey, generateKeyPairSync, privateDecrypt, X509Certificate } from 'node:crypto';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Refusal } from './cli.mjs';
import { must } from './run.mjs';
import { openZip } from './zip.mjs';

const STARTER = fileURLToPath(new URL('../java/PlayKey.java', import.meta.url));
const TOOL = /^Main-Class: com\.google\.[\w.]*ExportEncryptedPrivateKeyTool\s*$/m;
const FROM = 'Download it from the page of Play Console that asks for the key.';

/** The password goes to this program: any other one is refused. */
export function assertPepk(file) {
  if (!existsSync(file)) throw new Refusal(`${file} does not exist. ${FROM}`);
  let manifest = '';
  try { manifest = openZip(file).read('META-INF/MANIFEST.MF').toString('utf8'); } catch { /* not even a jar */ }
  if (!TOOL.test(manifest)) throw new Refusal(`${file} is not the pepk.jar of Google Play. ${FROM}`);
}

export function readPem(file) {
  if (!existsSync(file)) throw new Refusal(`${file} does not exist. ${FROM}`);
  const text = readFileSync(file, 'utf8');
  let key;
  try { key = text.includes('PRIVATE') ? null : createPublicKey(text); } catch { /* told below */ }
  if (key?.asymmetricKeyType !== 'rsa') throw new Refusal(`${file} is not the public key that Google Play gives (encryption_public_key.pem). ${FROM}`);
  return key;
}

/** Out of a zip of pepk: whose certificate it holds, and the key that nobody else can read. */
export function readExport(file) {
  const zip = openZip(file);
  return { certificate: new X509Certificate(zip.read('certificate.pem')), encrypted: zip.read('encryptedPrivateKey') };
}

/** An AES key encrypted with RSA (OAEP), and after it the private key wrapped with that one (RFC 5649). */
export function decrypt(encrypted, reader) {
  const size = reader.asymmetricKeyDetails.modulusLength / 8;
  const wrapping = privateDecrypt({ key: reader, oaepHash: 'sha1' }, encrypted.subarray(0, size));
  const unwrap = createDecipheriv('id-aes256-wrap-pad', wrapping, Buffer.from('A65959A6', 'hex'));
  return createPrivateKey({ key: Buffer.concat([unwrap.update(encrypted.subarray(size)), unwrap.final()]), format: 'der', type: 'pkcs8' });
}

const exportKey = (key, { pepk, pem, output }, { java }) => must(java, ['-cp', pepk, STARTER, pepk, `--keystore=${key.store}`, `--alias=${key.alias}`, `--output=${output}`, '--include-cert', '--rsa-aes-encryption', `--encryption-key-path=${pem}`], { secret: key.secret });

/** Exports the key for a reader made up here, and opens it as Google does. @returns what the encrypted part measures without its RSA piece */
async function rehearse(key, pepk, tools) {
  const folder = mkdtempSync(join(tmpdir(), 'pepk-'));
  const { publicKey, privateKey } = generateKeyPairSync('rsa', { modulusLength: 4096 });
  try {
    const [pem, output] = ['public.pem', 'key.zip'].map((name) => join(folder, name));
    writeFileSync(pem, publicKey.export({ type: 'spki', format: 'pem' }));
    await exportKey(key, { pepk, pem, output }, tools);
    const { certificate, encrypted } = readExport(output);
    if (certificate.fingerprint256 !== key.sha256 || !key.certificate.checkPrivateKey(decrypt(encrypted, privateKey))) throw new Error('What this pepk.jar exports is not the key of the app. Nothing was made for Google Play.');
    return encrypted.length - 512;
  } finally { rmSync(folder, { recursive: true, force: true }); }
}

/** The zip for Google Play. Only Google can open it, so before that the same program makes one that can be opened here. */
export async function exportForPlay(key, { pepk, pem, output }, tools) {
  assertPepk(pepk);
  const google = readPem(pem);
  const wrapped = await rehearse(key, pepk, tools);
  try {
    await exportKey(key, { pepk, pem, output }, tools);
    const { certificate, encrypted } = readExport(output);
    if (certificate.fingerprint256 !== key.sha256 || encrypted.length !== google.asymmetricKeyDetails.modulusLength / 8 + wrapped) throw new Error('The file for Google Play did not come out like the one of the trial. It was deleted.');
  } catch (error) { rmSync(output, { force: true }); throw error; }
}
