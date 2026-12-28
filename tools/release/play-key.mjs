// Makes the file with which Google Play signs the app with our key, and not with one of its own. See README.md.
//   node tools/release/play-key.mjs --keys <folder> --pepk <pepk.jar> --pem <encryption_public_key.pem> [--out <file.zip>]
import { existsSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { main, readOptions, Refusal } from './lib/cli.mjs';
import { openKey } from './lib/key.mjs';
import { exportForPlay } from './lib/pepk.mjs';
import { repositoryOf } from './lib/project.mjs';
import { findJava } from './lib/tools.mjs';
import { assertSameKey, readVersions } from './lib/versions.mjs';

const USAGE = 'node tools/release/play-key.mjs --keys <folder> --pepk <pepk.jar> --pem <encryption_public_key.pem> [--out <file.zip>]';

await main(async () => {
  const { keys = process.env.BRAINTRAIN_KEYS, pepk, pem, out } = readOptions({ keys: { type: 'string' }, pepk: { type: 'string' }, pem: { type: 'string' }, out: { type: 'string' } }, USAGE);
  if (!keys || !pepk || !pem) throw new Refusal(`It needs the folder of the key and the two files that Play Console gives:\n\n${USAGE}`);
  const output = out ? resolve(out) : resolve(keys, 'para-google-play_llave-cifrada.zip');
  const repository = repositoryOf(dirname(output));
  if (repository) throw new Refusal(`${output} is inside a git repository (${repository}). Give --out another place, or leave it out: then it goes next to the key.`);
  if (existsSync(output)) throw new Refusal(`${output} is there already. If Google Play asks for it again, delete that one first.`);
  const tools = findJava();
  const key = await openKey(resolve(keys), tools);
  assertSameKey(readVersions(), key.sha256);
  await exportForPlay(key, { pepk: resolve(pepk), pem: resolve(pem), output }, tools);
  console.log(`The file for Google Play is made:

  ${output}

It holds the certificate and the key of the app, encrypted so that only Google can read it. A trial with a reader made up
here gave back the same key. Upload it in the page of Play Console where the PEM came from, and delete it afterwards.

After that, the certificate of the app signing key that Google Play shows has to have this SHA-256:

  ${key.sha256}

If it is another one, do not publish: nobody who has the APK sent by hand could update.`);
});
