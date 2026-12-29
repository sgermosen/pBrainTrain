import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Refusal } from '../lib/cli.mjs';
import { Device, readInstalled, readLabels } from '../lib/device.mjs';

const node = (id, text, said = '') => `<node index="0" text="${text}" resource-id="" class="android.view.View" package="${id}" content-desc="${said}" checkable="false" bounds="[0,0][1080,2072]"`;

test('it reads the screen as somebody who does not see it hears it, and only what is of the app', () => {
  const xml = `<?xml version='1.0' encoding='UTF-8' standalone='yes' ?><hierarchy rotation="0">${node('com.example.train', '')}>${node('com.example.train', 'nothing', '4321 monedas. Pintar el tren')} />${node('com.other', 'Messages')} />${node('com.example.train', '«Sí» &amp; &quot;no&quot;&#10;&lt;3 a &gt; b')} /></node></hierarchy>`;
  assert.deepEqual(readLabels(xml, 'com.example.train'), ['4321 monedas. Pintar el tren', '«Sí» & "no"\n<3 a > b']);
  assert.deepEqual(readLabels('ERROR: could not get idle state.', 'com.example.train'), []);
});

test('it reads what Android knows of an installed app', () => {
  const dump = `Packages:
  Package [com.example.train] (6b1a2c3):
    userId=10171
    codePath=/data/app/~~x==/com.example.train-y==
    versionCode=7 minSdk=24 targetSdk=36
    versionName=1.2.0
    signatures=PackageSignatures{1e4dc0c version:3, signatures:[5c3b0f4], past signatures:[]}
    installerPackageName=com.android.vending
    lastUpdateTime=2026-12-26 17:41:14
    User 0: ceDataInode=8193 installed=true hidden=false suspended=false
      firstInstallTime=2026-12-23 02:28:10
`;
  assert.deepEqual(readInstalled(dump), { code: 7, name: '1.2.0', first: '2026-12-23 02:28:10', last: '2026-12-26 17:41:14', installer: 'com.android.vending' });
  assert.equal(readInstalled(dump.replace(/.*installerPackageName.*\n/, '')).installer, 'none');
});

test('a phone that is still starting is not taken for one without the app', async () => {
  const phone = new Device('adb', 'emulator-0');
  phone.run = async () => ({ code: 0, out: 'package:/data/app/x/base.apk\npackage:/data/app/x/split_config.en.apk\n', err: '' });
  assert.deepEqual(await phone.paths('com.example.train'), ['/data/app/x/base.apk', '/data/app/x/split_config.en.apk']);
  phone.run = async () => ({ code: 1, out: '', err: '' });
  assert.deepEqual(await phone.paths('com.example.train'), []);
  phone.run = async () => ({ code: 20, out: '', err: "cmd: Can't find service: package\n" });
  await assert.rejects(phone.paths('com.example.train'), (error) => error instanceof Refusal && /is not ready \(cmd: Can't find service: package\)/.test(error.message));
});

test('it believes the screen when it says the same twice', async () => {
  const phone = new Device('adb', 'emulator-0', 0);
  const screens = (...all) => { phone.watch = async () => all.shift() ?? ['more']; };
  screens([], [], ['Train'], ['Train', '12 coins'], ['Train', '12 coins'], ['Train', '13 coins']);
  assert.deepEqual(await phone.labels('com.example.train'), ['Train', '12 coins']);
  screens(['0 coins'], ['0 coins'], ['12 coins'], ['12 coins']);
  assert.deepEqual(await phone.labels('com.example.train', (labels) => labels.includes('12 coins')), ['12 coins'], 'the one that was asked for');
});

test('it waits for a file that the app has not written yet, and not for ever', async () => {
  const phone = new Device('adb', 'emulator-0', 0);
  const answers = ['', '', '/data/progress.json'];
  phone.root = async () => answers.shift() ?? '';
  assert.equal(await phone.appears('/data/progress.json'), true);
  assert.equal(await phone.appears('/data/progress.json'), false);
});

test('it gives a slow phone its time, and tells what keeps an app from opening', async () => {
  /** @param front what each look at the phone finds, the last one for ever @param drawn the look after which the game is drawn */
  const phone = (front, { drawn = Infinity, pid = '100' } = {}) => {
    const fake = new Device('adb', 'emulator-0', 0);
    let [looks, starts] = [0, 0];
    fake.launcher = async () => 'com.example.train/.Main';
    fake.pid = async () => pid;
    fake.isInFront = async () => front[Math.min(looks++, front.length - 1)];
    fake.shell = async (command) => { starts += command.startsWith('am start'); return command.startsWith('date') ? 'now' : command.startsWith('logcat') && looks >= drawn ? 'Fully drawn com.example.train/.Main: +9s' : ''; };
    return { open: () => fake.open('com.example.train'), starts: () => starts };
  };
  const slow = phone([...Array(12).fill(false), true], { drawn: 40 });
  assert.equal(await slow.open(), 'now');
  assert.equal(slow.starts(), 1, 'it was only slow');
  const shared = phone([true, ...Array(15).fill(false), true], { drawn: 20 });
  await shared.open();
  assert.equal(shared.starts(), 2, 'somebody else took the phone');
  await assert.rejects(phone([true]).open(), /never said that the game was drawn/);
  await assert.rejects(phone([false]).open(), /does not get to the front/);
  await assert.rejects(phone([true, false], { pid: '' }).open(), /closed while it was starting\. Android does not say why/);
});

test('it says how an app ended, and does not count that somebody closed it', async () => {
  const phone = new Device('adb', 'emulator-0');
  phone.shell = async () => `--------- beginning of system
I/ActivityManager( 2081): Killing 12932:com.example.train/u0a177 (adj 200): stop com.example.train due to from pid 13258
I/ActivityManager( 2081): Killing 13437:com.example.train/u0a177 (adj 0): depends on provider com.example.fonts/.Provider in dying proc com.example.fonts (adj -10000)
E/AndroidRuntime(13437): Process: com.example.train, PID: 13437`.replace(/^-.*\n/, '');
  assert.equal(await phone.endOf('com.example.train', 'now'), 'Killing 13437:com.example.train/u0a177 (adj 0): depends on provider com.example.fonts/.Provider in dying proc com.example.fonts (adj -10000); Process: com.example.train, PID: 13437');
});
