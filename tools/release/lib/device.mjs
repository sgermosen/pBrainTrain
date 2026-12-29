// A phone or an emulator, through adb. Every order names the one it is for: whatever else is plugged in is not touched.
import { setTimeout as pause } from 'node:timers/promises';
import { isDeepStrictEqual } from 'node:util';
import { Refusal } from './cli.mjs';
import { must, run } from './run.mjs';

const TEMP = '/data/local/tmp/rehearsal';
const HOME = '-a android.intent.action.MAIN -c android.intent.category.LAUNCHER';
const NAMED = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" };

/** What `uiautomator dump` holds of one app, as a screen reader would say it. */
export function readLabels(xml, id) {
  const plain = (text) => text.replace(/&(?:#(\d+)|(\w+));/g, (all, code, name) => (code ? String.fromCodePoint(code) : NAMED[name] ?? all));
  return [...xml.matchAll(/<node\b[^>]*>/g)].map(([node]) => Object.fromEntries([...node.matchAll(/([\w-]+)="([^"]*)"/g)].map(([, name, value]) => [name, plain(value)])))
    .filter((node) => node.package === id).map((node) => node['content-desc'] || node.text).filter(Boolean);
}

/** What `dumpsys package` says of an app that is installed. */
export function readInstalled(text) {
  const one = (pattern) => pattern.exec(text)?.[1].trim();
  return { code: Number(one(/^\s*versionCode=(\d+)/m)), name: one(/^\s*versionName=(.*)$/m), first: one(/\bfirstInstallTime=(\S+ \S+)/), last: one(/\blastUpdateTime=(\S+ \S+)/), installer: one(/\binstallerPackageName=(\S+)/) ?? 'none' };
}

export class Device {
  /**
   * @param serial the one that `adb devices` shows
   * @param rest what it waits before looking at the screen again
   */
  constructor(adb, serial, rest = 2000) { Object.assign(this, { adb, serial, rest }); }

  run(...args) { return run(this.adb, ['-s', this.serial, ...args]); }
  async shell(command) { return (await must(this.adb, ['-s', this.serial, 'shell', command])).out.trim(); }

  async describe() {
    const [model, version, abis] = (await this.shell('getprop ro.product.model; getprop ro.build.version.release; getprop ro.product.cpu.abilist')).split('\n');
    return `${model}, Android ${version}, ${abis}`;
  }

  /** How many times Android has started since the phone was switched on. An emulator on a computer that is too busy falls and starts again. */
  starts() { return this.shell('getprop sys.system_server.start_count'); }

  /** Only the emulators without Google Play and the phones for developers have it. It leaves adb as it was, for whoever shares it. */
  async hasRoot() { return (await this.run('shell', 'su 0 id -u')).out.trim() === '0'; }

  /** What bundletool asks for to choose the pieces of a phone. Its own way to find it out talks to every phone there is. */
  async spec() {
    const [abis, sdk, locale, density] = (await this.shell('getprop ro.product.cpu.abilist; getprop ro.build.version.sdk; echo "$(getprop persist.sys.locale) $(getprop ro.product.locale)"; wm density | tail -1')).split('\n');
    return { supportedAbis: abis.split(','), supportedLocales: [locale.trim().split(' ')[0]], screenDensity: Number(/\d+/.exec(density)[0]), sdkVersion: Number(sdk) };
  }

  /** Where the APKs of an app are, or nothing if it is not installed: then Android has nothing to say. */
  async paths(id) {
    const { code, out, err } = await this.run('shell', `pm path ${id}`);
    if (code !== 0 && `${out}${err}`.trim()) throw new Refusal(`${this.serial} is not ready (${`${out}${err}`.trim()}). Wait until it has started, and try again.`);
    return out.split('\n').map((line) => line.replace(/^package:/, '').trim()).filter((line) => line.endsWith('.apk'));
  }
  async installed(id) { return readInstalled(await this.shell(`dumpsys package ${id}`)); }
  /** What the icon of the home screen opens. */
  async launcher(id) { return (await this.shell(`cmd package resolve-activity --brief ${HOME} ${id}`)).split('\n').at(-1).trim(); }
  pull(from, to) { return must(this.adb, ['-s', this.serial, 'pull', from, to]); }

  /** @returns {Promise<string>} `Success`, or the name that Android gives to the refusal */
  async install(files, ...flags) {
    const { out, err } = await this.run(files.length > 1 ? 'install-multiple' : 'install', ...flags, ...files);
    return /^Success/m.test(out) ? 'Success' : /INSTALL_[A-Z_]+/.exec(`${out}${err}`)?.[0] ?? `${out}${err}`.trim();
  }
  uninstall(id) { return must(this.adb, ['-s', this.serial, 'uninstall', id]); }

  async pid(id) { return (await this.run('shell', `pidof ${id}`)).out.trim(); }
  async isInFront(id) { return (await this.shell('dumpsys activity activities')).split('\n').some((line) => /^\s*(topResumedActivity|mResumedActivity)\b/.test(line) && line.includes(` ${id}/`)); }

  /**
   * Opens a closed app from its icon and waits until it says that it is drawn (reportFullyDrawn). A busy phone takes long to
   * bring it to the front. If it stays behind, somebody who shares the phone has put another one there, and it starts again.
   */
  async open(id) {
    const component = await this.launcher(id);
    for (let times = 0; times < 5; times++) {
      await this.shell(`am force-stop ${id}`);
      const since = await this.shell("date +'%m-%d %H:%M:%S.000'");
      await this.shell(`am start -W ${HOME} -f 0x10200000 -n ${component}`);
      for (let behind = 0, looks = 0; behind < 15;) {
        if ((await this.shell(`logcat -d -T '${since}' -s ActivityTaskManager:I ActivityManager:I`)).includes(`Fully drawn ${id}/`)) return since;
        if (await this.isInFront(id)) { behind = 0; looks++; } else behind++;
        if (looks === 90) throw new Error('The app opened, and it never said that the game was drawn.');
        await pause(this.rest / 2);
      }
      if (!await this.pid(id)) throw new Error(`The app closed while it was starting. ${await this.endOf(id, since) || 'Android does not say why.'}`);
    }
    throw new Error('The app does not get to the front: somebody else is using the phone, or it is locked.');
  }

  /** What Android wrote since then about the end of an app: with what it crashed, or who killed it and why. A phone that is too busy kills some that have nothing wrong. */
  async endOf(id, since) {
    const lines = await this.shell(`logcat -d -b system,crash -v brief -T '${since}' | grep -E 'Killing [0-9]+:${id}/|Process: ${id},|>>> ${id} <<<' || true`);
    return lines.split('\n').map((line) => line.replace(/^.*?\): /, '').trim()).filter((line) => line && !line.includes(`: stop ${id}`)).join('; ');
  }

  /** As who goes to the home screen and then throws the app away. */
  async close(id) {
    if (await this.isInFront(id)) await this.shell('input keyevent HOME');
    await pause(3000);
    await this.shell(`am force-stop ${id}`);
  }

  /** Looks at the screen with the app in front from the first moment to the last. */
  async watch(id, look) {
    for (let times = 0; times < 10; times++) {
      if (await this.isInFront(id)) {
        const seen = await look();
        if (await this.isInFront(id)) return seen;
      } else await this.shell(`am start ${HOME} -f 0x10200000 -n ${await this.launcher(id)}`);
      await pause(this.rest);
    }
    throw new Error('The app does not stay in front: somebody else is using the phone, or it closed by itself.');
  }

  picture(id, file) {
    return this.watch(id, async () => {
      await this.shell(`screencap -p ${TEMP}.png`);
      await this.pull(`${TEMP}.png`, file);
      await this.shell(`rm ${TEMP}.png`);
    });
  }

  async read(id) {
    await this.run('shell', `uiautomator dump ${TEMP}.xml`);
    return readLabels((await this.run('shell', `cat ${TEMP}.xml; rm -f ${TEMP}.xml`)).out, id);
  }

  /** What the screen says, once it says the same twice: a web view tells nothing until somebody has asked, and then little by little. */
  async labels(id, isWhole = () => true) {
    let labels = [];
    for (let times = 0; times < 8; times++) {
      const before = labels;
      labels = await this.watch(id, () => this.read(id));
      if (labels.length && isDeepStrictEqual(labels, before) && isWhole(labels)) break;
      await pause(this.rest);
    }
    return labels;
  }

  /** The files of an app are for nobody else but root. */
  root(command) { return this.shell(`su 0 sh -c '${command}'`); }
  /** Waits for a file of an app: a slow phone takes its time to write the first one. */
  async appears(path) {
    for (let times = 0; times < 30; times++) {
      if (await this.root(`ls ${path} 2>/dev/null || true`)) return true;
      await pause(this.rest);
    }
    return false;
  }
  /** Writes inside a file that is there, so that it goes on being of the app. */
  async write(from, to) {
    await must(this.adb, ['-s', this.serial, 'push', from, `${TEMP}.txt`]);
    await this.root(`cat ${TEMP}.txt > ${to}`);
    await this.shell(`rm ${TEMP}.txt`);
  }
}
