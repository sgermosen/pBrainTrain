import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { STORE } from '../../../game/js/ui/share.js';
import { Refusal } from '../lib/cli.mjs';
import { isDemo, isInside, PAGE, project, readProject, repositoryOf, ROOT } from '../lib/project.mjs';

const csproj = (change = {}) => {
  const tags = { ApplicationTitle: 'Tren de Prueba', ApplicationId: 'com.example.train', ApplicationDisplayVersion: '1.2.0', ApplicationVersion: '7', ...change };
  return `<Project>\n<PropertyGroup>\n${Object.entries(tags).map(([tag, value]) => (value === null ? '' : `\t<${tag}>${value}</${tag}>`)).join('\n')}\n</PropertyGroup>\n</Project>`;
};

test('the csproj says once what the app is', () => {
  assert.deepEqual(readProject(csproj()), { id: 'com.example.train', title: 'Tren de Prueba', name: '1.2.0', code: 7 });
  const real = project();
  assert.ok(real.id && real.title && real.name && real.code > 0);
});

test('whoever gets a question from a friend is sent to this very app', () => {
  assert.equal(STORE, `https://play.google.com/store/apps/details?id=${project().id}`);
});

test('the game links to this repository, so nothing here asks for a donation: Google Play would take it as a way to pay outside the store', () => {
  assert.match(readFileSync(join(ROOT, 'mobile/src/BrainTrain.App/BrainTrain.App.csproj'), 'utf8'), /<SourceUrl[^>]*>https:\/\/github\.com\/sgermosen\/pBrainTrain<\/SourceUrl>/);
  assert.doesNotMatch(readFileSync(join(ROOT, 'README.md'), 'utf8'), /paypal\.(com|me)|ko-fi|buymeacoffee|patreon|github\.com\/sponsors|\/contribuir|\bdon(at|ar\b|ación|aciones)/i);
  assert.ok(!existsSync(join(ROOT, '.github/FUNDING.yml')), 'the button «Sponsor» of GitHub');
});

test('one that leaves something out, repeats it or works it out is refused', () => {
  for (const change of [{ ApplicationId: null }, { ApplicationId: '$(MyId)' }, { ApplicationId: 'train' }, { ApplicationVersion: '1.0' }, { ApplicationDisplayVersion: '' }]) assert.throws(() => readProject(csproj(change)), Refusal, JSON.stringify(change));
  assert.throws(() => readProject(csproj() + csproj()), /has to say ApplicationId once/);
});

test('it sees the line of the demo however it is written, and not a mention of it', () => {
  for (const line of ['<meta name="demo" content="on">', "<META content='on' name='demo'/>", '<meta\n  name=demo>', '<meta name = "demo">']) assert.ok(isDemo(`<head>${line}</head>`), line);
  for (const line of ['<meta name="demographics">', '<p>name="demo"</p>', '<meta name="description" content="a demo">', '']) assert.ok(!isDemo(`<head>${line}</head>`), line);
  assert.equal(isDemo(readFileSync(PAGE, 'utf8').replace(/<meta name="demo"[^>]*>/, '')), false);
});

test('it knows what is inside the repository, also when it does not exist yet', () => {
  for (const folder of [ROOT, join(ROOT, 'releases'), join(ROOT, 'not', 'there', 'yet'), join(ROOT, 'game', '..', 'out')]) assert.ok(isInside(folder, ROOT), folder);
  for (const folder of [join(ROOT, '..'), join(ROOT, '..', 'releases'), `${ROOT}-releases`, tmpdir()]) assert.ok(!isInside(folder, ROOT), folder);
  if (process.platform === 'win32') assert.ok(isInside(join(ROOT.toUpperCase(), 'out'), ROOT));
  assert.equal(repositoryOf(join(ROOT, 'game', 'nothing', 'here')).toLowerCase(), ROOT.toLowerCase());
  const outside = mkdtempSync(join(tmpdir(), 'outside-'));
  assert.equal(repositoryOf(outside), null);
  mkdirSync(join(outside, '.git'));
  assert.ok(repositoryOf(join(outside, 'keys')));
});
