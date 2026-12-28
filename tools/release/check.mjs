// Looks at everything that a package has to be before anybody gets it. See README.md.
//   node tools/release/check.mjs <file.apk or file.aab> … [--keys <folder>] [--rehearsal]
// It asks for a version of versions.json, and takes from there its certificate. --rehearsal is for a package that is not
// in the list: then the key says which certificate it has to have.
import { existsSync } from 'node:fs';
import { resolve } from 'node:path';
import { main, readOptions, Refusal } from './lib/cli.mjs';
import { judge, passes, release, table } from './lib/checks.mjs';
import { openKey } from './lib/key.mjs';
import { readPackage } from './lib/package.mjs';
import { project } from './lib/project.mjs';
import { findPackageTools } from './lib/tools.mjs';
import { readVersions } from './lib/versions.mjs';

const USAGE = 'node tools/release/check.mjs <file.apk or file.aab> … [--keys <folder>] [--rehearsal]';

await main(async () => {
  const { keys = process.env.BRAINTRAIN_KEYS, rehearsal, files } = readOptions({ keys: { type: 'string' }, rehearsal: { type: 'boolean' } }, USAGE, { files: true });
  if (!files.length) throw new Refusal(`It needs a package to look at:\n\n${USAGE}`);
  if (rehearsal && !keys) throw new Refusal(`A package that is not in versions.json is compared with a key:\n\n${USAGE}`);
  for (const file of files) if (!existsSync(file)) throw new Refusal(`${resolve(file)} does not exist.`);
  const tools = findPackageTools();
  const key = keys ? await openKey(resolve(keys), tools) : null;
  const versions = readVersions();
  const certificate = key?.sha256 ?? versions.at(-1)?.certificate;
  if (!certificate) throw new Refusal('There is no version yet to take the certificate from. Say with --keys which key signs the app.');
  for (const file of files) {
    const facts = await readPackage(resolve(file), tools);
    const version = versions.find((one) => one[facts.kind] === facts.sha256);
    const rows = judge(facts, { ...release(), id: project().id, code: version?.code, name: version?.name, certificate });
    if (!rehearsal) {
      rows.unshift(version ? { what: 'in versions.json', ok: true, found: `${version.name} (${version.code}), ${version.date}, commit ${version.commit.slice(0, 7)}` }
        : { what: 'in versions.json', ok: false, found: 'no', why: 'It is a test, a rehearsal or a file that changed. Nobody gets one of those: the next version could take its number.' });
    }
    console.log(`${table(facts, rows)}\n`);
    if (!passes(rows)) process.exitCode = 1;
  }
});
