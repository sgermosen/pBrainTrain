// Finds the programs that a version needs: first where a variable says, then in the places where they usually are.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { basename, delimiter, dirname, join } from 'node:path';
import { Refusal } from './cli.mjs';

/** Orders 36.0.0 after 9.1.0. */
export const byVersion = (a, b) => a.localeCompare(b, 'en', { numeric: true });

const list = (folder) => { try { return readdirSync(folder); } catch { return []; } };
const inside = (folder, name) => list(folder).filter((entry) => name.test(entry)).sort(byVersion).map((entry) => join(folder, entry));

/** What the search depends on, so that a test can pretend to be another computer. */
const here = { env: process.env, platform: process.platform, home: homedir() };
const exe = ({ platform }) => (platform === 'win32' ? '.exe' : '');
const onPath = ({ env }, program) => (env.PATH ?? env.Path ?? '').split(delimiter).filter((folder) => folder && existsSync(join(folder, program)));

function findIn(places, pieces, missing) {
  for (const place of places) {
    const found = Object.fromEntries(Object.entries(pieces).map(([name, piece]) => [name, join(place, piece)]));
    if (Object.values(found).every((file) => existsSync(file))) return found;
  }
  throw new Refusal(missing);
}

function javaOf(home) {
  try { return Number(/^JAVA_VERSION="(\d+)/m.exec(readFileSync(join(home, 'release'), 'utf8'))?.[1] ?? 0); } catch { return 0; }
}

/** .NET for Android asks for Java 17: with several installed, the closest from there up. */
export function findJava(computer = here) {
  const { env, platform, home } = computer;
  const roots = {
    win32: ['Microsoft', 'Eclipse Adoptium', 'Java', 'Android/openjdk'].map((maker) => join(env.ProgramFiles ?? 'C:/Program Files', maker)),
    darwin: ['/Library/Java/JavaVirtualMachines', join(home, 'Library/Java/JavaVirtualMachines')],
  }[platform] ?? ['/usr/lib/jvm'];
  const installed = roots.flatMap((root) => inside(root, /./)).map((folder) => (platform === 'darwin' ? join(folder, 'Contents/Home') : folder));
  const others = [...onPath(computer, `keytool${exe(computer)}`).map((folder) => dirname(folder)), ...installed].sort((a, b) => javaOf(a) - javaOf(b));
  return findIn([env.JAVA_HOME, ...others].filter((place) => place && javaOf(place) >= 17), Object.fromEntries(['java', 'keytool', 'jarsigner', 'jar'].map((name) => [name, `bin/${name}${exe(computer)}`])),
    'There is no JDK here, 17 or newer (keytool, jarsigner). Install Microsoft OpenJDK 17, or write in JAVA_HOME the folder of the one you have.');
}

function androidFolders({ env, platform, home }) {
  const usual = {
    win32: [join(env['ProgramFiles(x86)'] ?? 'C:/Program Files (x86)', 'Android/android-sdk'), join(env.LOCALAPPDATA ?? join(home, 'AppData/Local'), 'Android/Sdk')],
    darwin: [join(home, 'Library/Android/sdk'), join(home, 'Library/Developer/Xamarin/android-sdk-macosx')],
  }[platform] ?? [join(home, 'Android/Sdk'), '/usr/lib/android-sdk', '/usr/local/lib/android/sdk'];
  return [env.ANDROID_HOME, env.ANDROID_SDK_ROOT, ...usual].filter(Boolean);
}

/** The first zipalign that knows about pages of 16 KB is the one of the build-tools 35. */
export function findBuildTools(computer = here) {
  const places = androidFolders(computer).flatMap((sdk) => inside(join(sdk, 'build-tools'), /^\d+(\.\d+)*$/).reverse()).filter((folder) => byVersion(basename(folder), '35') >= 0);
  return findIn(places, { aapt2: `aapt2${exe(computer)}`, zipalign: `zipalign${exe(computer)}`, apksigner: 'lib/apksigner.jar' },
    'The build-tools of Android are missing, 35 or newer (aapt2, zipalign, apksigner). Install them with the SDK Manager, or write in ANDROID_HOME the folder of the SDK.');
}

export const findAdb = (computer = here) => findIn(androidFolders(computer), { adb: `platform-tools/adb${exe(computer)}` },
  'adb is missing (the platform-tools of Android). Install it with the SDK Manager, or write in ANDROID_HOME the folder of the SDK.').adb;

/** It comes with .NET for Android, which makes the bundle with it. */
export function findBundletool(computer = here) {
  const { env, platform, home } = computer;
  const usual = { win32: [join(env.ProgramFiles ?? 'C:/Program Files', 'dotnet')], darwin: ['/usr/local/share/dotnet'] }[platform] ?? ['/usr/share/dotnet', '/usr/lib/dotnet'];
  const roots = [env.DOTNET_ROOT, ...onPath(computer, `dotnet${exe(computer)}`), ...usual, join(home, '.dotnet')].filter(Boolean);
  const packs = roots.flatMap((root) => inside(join(root, 'packs'), /^Microsoft\.Android\.Sdk\.(Windows|Darwin|Linux)$/)).flatMap((pack) => inside(pack, /^\d/).reverse());
  return findIn(packs, { jar: 'tools/bundletool.jar' }, 'bundletool.jar is missing. It comes with .NET for Android: dotnet workload install maui-android').jar;
}

/** What it takes to look inside a package and to sign it. */
export const findPackageTools = () => ({ ...findJava(), ...findBuildTools(), bundletool: findBundletool() });
