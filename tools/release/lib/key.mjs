// The key that signs the app. It lives outside the repository, in a folder with its keystore and the .env that opens it.
// The names of those files and the note next to them are in Spanish: they are for the owner of the app.
import { randomInt, X509Certificate } from 'node:crypto';
import { appendFileSync, chmodSync, existsSync, mkdirSync, mkdtempSync, readdirSync, renameSync, rmSync, statSync, truncateSync, writeFileSync } from 'node:fs';
import { EOL, tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { Refusal } from './cli.mjs';
import { addToEnv, readEnv } from './env-file.mjs';
import { note } from './note.mjs';
import { must, run } from './run.mjs';

const STORE = 'ANDROID_KEYSTORE';
const ALIAS = 'ANDROID_KEY_ALIAS';
const PASSWORD = 'ANDROID_KEYSTORE_PASSWORD';
const SHA256 = 'ANDROID_KEY_SHA256';
const NAMES = [STORE, ALIAS, PASSWORD, SHA256];

/** Google Play asks for one that is valid after 2033, and people keep an app for longer than that. */
const YEARS = 40;
const LETTERS = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789';

export const isDebugKey = (certificate) => /\bCN=Android Debug\b/.test(certificate.subject);
export const certificatesIn = (text) => [...text.matchAll(/-----BEGIN CERTIFICATE-----[\s\S]+?-----END CERTIFICATE-----/g)].map(([pem]) => new X509Certificate(pem));

const english = '-J-Duser.language=en';
const opened = ({ store, alias }) => ['-keystore', store, '-storetype', 'PKCS12', '-storepass:env', PASSWORD, ...alias ? ['-alias', alias] : []];

async function exportCertificate(key, { keytool }) {
  const { code, out, err } = await run(keytool, [english, '-exportcert', '-rfc', ...opened(key)], { secret: key.secret });
  const [certificate] = certificatesIn(out);
  if (code !== 0 || !certificate) throw new Refusal(`${key.store} does not open with the alias and the password of the .env next to it: ${`${out}${err}`.trim().split('\n').at(-1)}`);
  return certificate;
}

/**
 * Opens the key of a folder and makes sure that it is the one that its .env speaks of.
 * @returns {Promise<{ store: string, alias: string, certificate: X509Certificate, sha256: string, secret: object }>} the
 *   password only travels in `secret`, which does not show when the key is printed
 */
export async function openKey(folder, tools, certificateOf = exportCertificate) {
  const file = join(folder, '.env');
  if (!existsSync(file)) throw new Refusal(`There is no key in ${folder} (it has no .env). Give --keys the folder of the key of the app; if the app has none yet, new-key.mjs makes it.`);
  const env = readEnv(file);
  const missing = NAMES.filter((name) => !env.get(name));
  if (missing.length) throw new Refusal(`${file} does not say ${missing.join(', ')}. Bring it back from the backup; if the app never had a key, new-key.mjs makes it.`);
  const key = { store: resolve(folder, env.get(STORE)), alias: env.get(ALIAS) };
  Object.defineProperty(key, 'secret', { value: { [PASSWORD]: env.get(PASSWORD) } });
  if (!existsSync(key.store)) throw new Refusal(`The keystore is not there: ${key.store}. Bring it back from the backup. A new one is of no use: Android would not take what it signs for an update.`);
  const certificate = await certificateOf(key, tools);
  if (certificate.fingerprint256 !== env.get(SHA256).toUpperCase()) throw new Refusal(`${key.store} is not the key that ${file} expects: its certificate is ${certificate.fingerprint256}, and ${SHA256} says ${env.get(SHA256)}. Bring both files back from the same backup.`);
  if (isDebugKey(certificate)) throw new Refusal(`${key.store} is the debug key of Android. Google Play turns it down, and any computer has another one.`);
  return Object.assign(key, { certificate, sha256: certificate.fingerprint256 });
}

/** Signs what a bundle is, a jar. */
export function signJar(key, from, to, { jarsigner }) {
  return must(jarsigner, [english, '-keystore', key.store, '-storetype', 'PKCS12', '-storepass:env', PASSWORD, '-sigalg', 'SHA256withRSA', '-digestalg', 'SHA-256', '-signedjar', to, from, key.alias], { secret: key.secret });
}

export function signApk(key, from, to, { java, apksigner }) {
  return must(java, ['-jar', apksigner, 'sign', '--ks', key.store, '--ks-type', 'PKCS12', '--ks-key-alias', key.alias, '--ks-pass', `env:${PASSWORD}`, '--v4-signing-enabled', 'false', '--out', to, from], { secret: key.secret });
}

/** Whether every file of a jar is signed and as it was, and by whom. */
export async function readJarSigners(file, { keytool, jarsigner }) {
  // 4: nobody else vouches for the certificate, which is how Android wants it. The rest is a jar that was touched or that holds something unsigned.
  const { code, out, err } = await run(jarsigner, [english, '-verify', '-strict', file]);
  const { out: printed } = await must(keytool, [english, '-printcert', '-rfc', '-jarfile', file]);
  return { whole: code === 0 || code === 4, problem: `${out}${err}`.trim(), certificates: certificatesIn(printed) };
}

/** One app has one key for as long as it lives. */
function assertNoKey(folder) {
  const only = 'An app has one key for life: what a second one signs cannot update what the first one signed.';
  const stores = existsSync(folder) ? readdirSync(folder).filter((name) => /\.(p12|pfx|jks|keystore)$/i.test(name)) : [];
  if (stores.length) throw new Refusal(`There is a keystore in ${folder} already: ${stores.join(', ')}. ${only} If it belongs to something else, give --keys another folder.`);
  const file = join(folder, '.env');
  const taken = existsSync(file) ? NAMES.filter((name) => readEnv(file).has(name)) : [];
  if (taken.length) throw new Refusal(`${file} speaks of a key already (${taken.join(', ')}), and its keystore is not there. ${only} Look for it in the backup.`);
}

/** The name in the certificate, which anybody who has the app can read. */
const distinguished = (owner) => (owner.includes('=') ? owner : `CN=${owner.replace(/[,+"\\<>;]/g, '\\$&')}`);

async function assertSigns(key, tools) {
  const folder = mkdtempSync(join(tmpdir(), 'signing-'));
  try {
    const [plain, signed] = ['plain.jar', 'signed.jar'].map((name) => join(folder, name));
    writeFileSync(join(folder, 'proof.txt'), key.sha256);
    await must(tools.jar, ['--create', '--file', plain, '-C', folder, 'proof.txt']);
    await signJar(key, plain, signed, tools);
    const { whole, problem, certificates } = await readJarSigners(signed, tools);
    if (!whole || certificates.length !== 1 || certificates[0].fingerprint256 !== key.sha256) throw new Error(`The new key does not sign as it should: ${problem}`);
  } finally { rmSync(folder, { recursive: true, force: true }); }
}

/**
 * Makes the key of an app: a keystore, what opens it in the .env (whatever that file had stays) and a note. It is read
 * back from the disk and signs something before it is given for good; if anything goes wrong, the folder is left as it was.
 */
export async function createKey(folder, { id, owner, bits = 4096 }, tools) {
  assertNoKey(folder);
  if (!existsSync(dirname(folder))) throw new Refusal(`${dirname(folder)} does not exist, and ${basename(folder)} would go inside it.`);
  mkdirSync(folder, { recursive: true });
  const alias = id.split('.').at(-1);
  const [store, env, readme] = [`${alias}_llave-de-firma-android.p12`, '.env', 'LEEME.txt'].map((name) => join(folder, name));
  const sizes = new Map([env, readme].map((file) => [file, existsSync(file) ? statSync(file).size : null]));
  const secret = { [PASSWORD]: Array.from({ length: 40 }, () => LETTERS[randomInt(LETTERS.length)]).join('') };
  // It gets its name once its password is written down: one whose password died with this program is of no use, and would pass for the key of the app.
  const draft = `${store}.unfinished`;
  try {
    rmSync(draft, { force: true });
    const made = await run(tools.keytool, [english, '-genkeypair', ...opened({ store: draft, alias }), '-keyalg', 'RSA', '-keysize', String(bits), '-validity', String(Math.ceil(YEARS * 365.25)), '-dname', distinguished(owner)], { secret });
    if (made.code !== 0) throw new Refusal(`keytool did not make the key: ${`${made.out}${made.err}`.trim().split('\n').at(-1)}`);
    chmodSync(draft, 0o600);
    const certificate = await exportCertificate({ store: draft, alias, secret }, tools);
    addToEnv(env, [`${STORE}=${basename(store)}`, `${ALIAS}=${alias}`, `${PASSWORD}=${secret[PASSWORD]}`, `${SHA256}=${certificate.fingerprint256}`]);
    renameSync(draft, store);
    const day = (date) => new Date(date).toISOString().slice(0, 10);
    const text = note({ id, store: basename(store), sha256: certificate.fingerprint256, until: day(certificate.validTo), today: day(Date.now()) }).replaceAll('\n', EOL);
    // The mark at the start is for the old programs of Windows, which without it break the accents.
    appendFileSync(readme, sizes.get(readme) ? `${EOL}${EOL}${text}` : `\uFEFF${text}`);
    const key = await openKey(folder, tools);
    await assertSigns(key, tools);
    return key;
  } catch (error) {
    for (const file of [draft, store]) rmSync(file, { force: true });
    for (const [file, size] of sizes) if (size === null) rmSync(file, { force: true }); else truncateSync(file, size);
    throw error;
  }
}
