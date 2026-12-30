// What the repository says of the app, and in what state it is.
import { existsSync, readFileSync, realpathSync } from 'node:fs';
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { CONTENT } from '../../../content/where.mjs';
import { isCurrent } from '../../../game/dev/bank.mjs';
import { Refusal } from './cli.mjs';
import { must } from './run.mjs';

export const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '../../..');
export const APP = join(ROOT, 'mobile/src/BrainTrain.App');
export const PAGE = join(ROOT, 'game/index.html');

const FACTS = { id: 'ApplicationId', title: 'ApplicationTitle', name: 'ApplicationDisplayVersion', code: 'ApplicationVersion' };

/** The package id, the title, and the version, from the only place where they are written. */
export function readProject(text) {
  const facts = Object.fromEntries(Object.entries(FACTS).map(([fact, tag]) => {
    const found = [...text.matchAll(new RegExp(`<${tag}(?:\\s[^>]*)?>\\s*([^<]*?)\\s*</${tag}>`, 'g'))].map(([, value]) => value);
    if (found.length !== 1 || !found[0] || found[0].includes('$(')) throw new Refusal(`BrainTrain.App.csproj has to say ${tag} once, in plain text.`);
    return [fact, found[0]];
  }));
  if (!/^[A-Za-z]\w*(\.[A-Za-z]\w*)+$/.test(facts.id)) throw new Refusal(`${facts.id} is not a package id for Android.`);
  if (!/^\d+$/.test(facts.code)) throw new Refusal(`ApplicationVersion has to be a whole number, and it says ${facts.code}.`);
  return { ...facts, code: Number(facts.code) };
}

export const project = () => readProject(readFileSync(join(APP, 'BrainTrain.App.csproj'), 'utf8'));

/** The page of the game that makes a pretended shop and skips days: only for trying it. */
export const isDemo = (html) => /<meta\b[^>]*\bname\s*=\s*["']?demo\b/i.test(html);

const git = async (...args) => (await must('git', ['-C', ROOT, ...args])).out;

/** What differs from the last commit. What git ignores is not in it. */
export const changes = async () => (await git('status', '--porcelain')).split('\n').filter(Boolean);
/** The files of the last commit in a folder, as they are called from the root. */
export const tracked = async (folder) => (await git('ls-files', '-z', '--', folder)).split('\0').filter((name) => name.trim());
export const commit = async () => (await git('rev-parse', 'HEAD')).trim();
/** What the game carries and git ignores: its questions, packed. */
export const PACKED = 'game/js/engine/content.js';
/** The commit of the questions that are packed. They live in another repository, which is private (content/where.mjs). */
export async function questions() {
  if (!CONTENT) throw new Refusal('The real questions are not here, and a version cannot go out with made-up ones. content/README.md says where they go.');
  if (!isCurrent()) throw new Refusal(`${PACKED} is not what the questions of ${CONTENT} say now. Run node game/dev/bank.mjs, and play a little before making a version.`);
  const theirs = async (...args) => (await must('git', ['-C', CONTENT, ...args])).out.trim();
  const changed = await theirs('status', '--porcelain', '--', '.');
  if (changed) throw new Refusal(`There are questions that are not in any commit of their repository, and a version has to be possible to make again:\n${changed}`);
  return theirs('rev-parse', 'HEAD');
}
/** The folders where this repository is checked out, the worktrees included. */
export const checkouts = async () => [...(await git('worktree', 'list', '--porcelain')).matchAll(/^worktree (.+)$/gm)].map(([, folder]) => folder);

/** The folder as it is on the disk, also when it, or some of its parents, do not exist yet. */
function real(folder) {
  const whole = resolve(folder);
  if (existsSync(whole)) return realpathSync.native(whole);
  return dirname(whole) === whole ? whole : join(real(dirname(whole)), basename(whole));
}

export function isInside(folder, parent) {
  const way = relative(real(parent), real(folder));
  return way !== '..' && !way.startsWith(`..${sep}`) && !isAbsolute(way);
}

/** The repository that a folder belongs to, if it does. */
export function repositoryOf(folder) {
  for (let here = real(folder); ; here = dirname(here)) {
    if (existsSync(join(here, '.git'))) return here;
    if (dirname(here) === here) return null;
  }
}
