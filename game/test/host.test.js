import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';

const kept = new Map();
globalThis.location = { hostname: 'localhost' };
globalThis.document = { documentElement: { style: { setProperty() {} } } };
globalThis.localStorage = { getItem: (key) => kept.get(key) ?? null, setItem: (key, text) => { kept.set(key, text); } };
const { Host } = await import('../js/host.js');

const KEY = 'braintrain.save';
const save = (coins, saves) => JSON.stringify({ coins, saves });

/** A tab of the browser: its own window over the storage that all of them share. */
async function tab() {
  globalThis.window = new EventTarget();
  const host = await new Host().connect();
  host.onElsewhere = () => { host.asked = (host.asked ?? 0) + 1; };
  return { host, store: host.store, window: globalThis.window };
}

beforeEach(() => kept.clear());

test('a tab keeps writing while nobody else does', async () => {
  const { store, host } = await tab();
  store.save(save(5, 1));
  store.save(save(10, 2));
  assert.equal(kept.get(KEY), save(10, 2));
  assert.equal(host.asked, undefined);
});

test('the older of two tabs gives way instead of erasing what was won in the other', async () => {
  const old = await tab();
  old.store.save(save(25, 7));
  const recent = await tab();
  assert.equal(recent.store.load(), save(25, 7));
  recent.store.save(save(125, 8));
  old.store.save(save(25, 8));
  old.store.save(save(25, 9));
  assert.equal(kept.get(KEY), save(125, 8));
  assert.equal(old.host.asked, 1);
  assert.equal(recent.host.asked, undefined);
});

test('it notices at once, before it has anything to save', async () => {
  const old = await tab();
  old.store.save(save(25, 7));
  const recent = await tab();
  recent.store.save(save(30, 8));
  old.window.dispatchEvent(new Event('storage'));
  assert.equal(old.host.asked, 1);
  recent.window.dispatchEvent(new Event('storage'));
  assert.equal(recent.host.asked, undefined, 'the late news of its own words is not somebody else');
});

test('of the copies that could not be opened, the one that stays aside is the one with more in it', async () => {
  const { store } = await tab();
  const [long, short] = ['{"facts":{"a":1,"b":2},"saves":90', '{"facts":{},"saves":92'];
  store.aside(short);
  store.aside(long);
  store.aside(short);
  assert.equal(kept.get(`${KEY}.broken`), long);
});

test('a link right behind an answer that came late goes on to the page that starts again', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const seen = [];
  globalThis.history = { replaceState: (state, title, url) => seen.push(url) };
  globalThis.location.reload = () => seen.push('reload');
  const { host, store } = await tab();
  host.onLink = (hash) => seen.push(`here ${hash}`);
  store.save(save(5, 1));
  host.late = true;
  host.hear({ t: 'host', save: save(90, 40), platform: 'android', version: '2.0' });
  store.save(save(6, 2));
  host.hear({ t: 'link', hash: '#r1.abc' });
  t.mock.timers.tick(1000);
  assert.deepEqual(seen, ['#r1.abc', 'reload']);
  assert.equal(kept.get(KEY), save(90, 40), 'the page that leaves writes nothing over the good copy');
});

test('a copy of the progress goes to the app and comes back from it, and nobody waits for the answer to an older question', async () => {
  const { host } = await tab();
  const sent = [];
  Object.assign(host, { ready: true, send: (t, rest) => sent.push([t, rest]) });
  const kept = host.keepCopy('{"saves":3}', 'Chispas Mentales.json');
  host.hear({ t: 'kept', why: 'done' });
  assert.equal(await kept, 'done');
  const [first, second] = [host.pickCopy(), host.pickCopy()];
  host.hear({ t: 'picked', text: '{"saves":3}' });
  assert.deepEqual([await first, await second], [null, '{"saves":3}']);
  const none = host.pickCopy();
  host.hear({ t: 'picked', text: null });
  assert.equal(await none, null);
  assert.deepEqual(sent, [['keep', { data: '{"saves":3}' }], ['pick', undefined], ['pick', undefined], ['pick', undefined]]);
});

test('the app says once what it lives on and which pages it can open, and a browser has none of it', async () => {
  const { host } = await tab();
  const said = () => [host.funding, host.policy, host.contribute, host.source];
  assert.deepEqual(said(), [{ ads: false, shop: false }, false, false, false]);
  host.greet({ save: null, platform: 'android', version: '2.0', ads: true, shop: false, policy: true, source: true });
  assert.deepEqual(said(), [{ ads: true, shop: false }, true, false, true]);
  host.greet({ save: null, top: 24, platform: 'android', version: '2.0' });
  assert.deepEqual(said(), [{ ads: true, shop: false }, true, false, true], 'a turn of the phone changes nothing of that');
});

test('a browser that forgets or forbids the storage does not stop the game', async () => {
  const { store, host } = await tab();
  store.save(save(5, 1));
  kept.clear();
  store.save(save(10, 2));
  assert.equal(kept.get(KEY), save(10, 2));
  globalThis.localStorage.setItem = () => { throw new Error('private mode'); };
  store.save(save(15, 3));
  store.save(save(20, 4));
  assert.equal(host.asked, undefined);
});
