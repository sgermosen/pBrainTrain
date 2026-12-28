// Makes the key that signs the app, once in its life. See README.md.
//   node tools/release/new-key.mjs --keys <folder> --name "CN=<you or your brand>, C=DO"
import { basename, resolve } from 'node:path';
import { main, readOptions, Refusal } from './lib/cli.mjs';
import { createKey } from './lib/key.mjs';
import { project, repositoryOf } from './lib/project.mjs';
import { findJava } from './lib/tools.mjs';

const USAGE = 'node tools/release/new-key.mjs --keys <folder> --name "CN=<you or your brand>, C=<country>"';

await main(async () => {
  const { keys = process.env.BRAINTRAIN_KEYS, name } = readOptions({ keys: { type: 'string' }, name: { type: 'string' } }, USAGE);
  if (!keys || !name) throw new Refusal(`It needs the folder of the keys and the name for the certificate:\n\n${USAGE}`);
  const folder = resolve(keys);
  const repository = repositoryOf(folder);
  if (repository) throw new Refusal(`${folder} is inside a git repository (${repository}). A key that gets into one is a key that everybody may have some day. Keep it in a folder of its own.`);
  const { id } = project();
  const { store, sha256, certificate } = await createKey(folder, { id, owner: name }, findJava());
  console.log(`The key of ${id} is made, and it opens and signs.

  ${store}
  ${resolve(folder, '.env')}
  ${resolve(folder, 'LEEME.txt')}

  ${certificate.subject.replaceAll('\n', ', ')}, valid until ${certificate.validTo}
  SHA-256 of its certificate: ${sha256}

Now, before anything else, copy the folder ${basename(folder)} to two places outside this computer.
Without it nobody can ever update the app, and nobody can make it again.`);
});
