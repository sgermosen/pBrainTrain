import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { byVersion, findAdb, findBuildTools, findBundletool, findJava } from '../lib/tools.mjs';

/** A computer with nothing but these files, one for each platform. */
function computer(platform, files, env = {}) {
  const home = mkdtempSync(join(tmpdir(), 'computer-'));
  for (const [name, content] of Object.entries(files)) { mkdirSync(dirname(join(home, name)), { recursive: true }); writeFileSync(join(home, name), content); }
  const inside = Object.fromEntries(Object.entries(env).map(([name, value]) => [name, join(home, value)]));
  return { platform, home, env: platform === 'win32' ? { ProgramFiles: join(home, 'Program Files'), 'ProgramFiles(x86)': join(home, 'x86'), LOCALAPPDATA: join(home, 'Local'), ...inside } : inside };
}
const jdk = (folder, version, exe = '') => ({ [`${folder}/release`]: `IMPLEMENTOR="Somebody"\nJAVA_VERSION="${version}"\n`, ...Object.fromEntries(['java', 'keytool', 'jarsigner', 'jar'].map((name) => [`${folder}/bin/${name}${exe}`, ''])) });
const tools = (folder, exe = '') => ({ [`${folder}/aapt2${exe}`]: '', [`${folder}/zipalign${exe}`]: '', [`${folder}/lib/apksigner.jar`]: '' });

test('versions go in the order of their numbers', () => {
  assert.deepEqual(['36.0.0', '9.1.0', '35.0.1', '36.0.0.1'].sort(byVersion), ['9.1.0', '35.0.1', '36.0.0', '36.0.0.1']);
});

test('of several versions of Java it takes the closest to the one of .NET, and never an older one', () => {
  const windows = computer('win32', { ...jdk('Program Files/Java/jdk-21', '21.0.2', '.exe'), ...jdk('Program Files/Microsoft/jdk-17.0.9.8-hotspot', '17.0.9', '.exe'), ...jdk('Program Files/Java/jdk-11', '11.0.1', '.exe') });
  assert.equal(findJava(windows).keytool, join(windows.home, 'Program Files/Microsoft/jdk-17.0.9.8-hotspot/bin/keytool.exe'));
  const told = computer('linux', { ...jdk('mine', '21.0.2'), ...jdk('old', '11.0.1') }, { JAVA_HOME: 'mine' });
  assert.equal(findJava(told).java, join(told.home, 'mine/bin/java'));
  if (process.platform !== 'linux') assert.throws(() => findJava(computer('linux', jdk('old', '11.0.1'), { JAVA_HOME: 'old' })), /no JDK here, 17 or newer .*JAVA_HOME/);
});

test('it takes the newest build-tools, and none that knows nothing of pages of 16 KB', () => {
  const windows = computer('win32', { ...tools('x86/Android/android-sdk/build-tools/36.0.0', '.exe'), ...tools('x86/Android/android-sdk/build-tools/9.0.0', '.exe'), ...tools('x86/Android/android-sdk/build-tools/37.0.0-rc1', '.exe') });
  assert.equal(findBuildTools(windows).aapt2, join(windows.home, 'x86/Android/android-sdk/build-tools/36.0.0/aapt2.exe'));
  const mac = computer('darwin', tools('sdk/build-tools/35.0.0'), { ANDROID_HOME: 'sdk' });
  assert.equal(findBuildTools(mac).zipalign, join(mac.home, 'sdk/build-tools/35.0.0/zipalign'));
  assert.throws(() => findBuildTools(computer('win32', tools('Local/Android/Sdk/build-tools/34.0.0', '.exe'))), /build-tools of Android are missing, 35 or newer .*ANDROID_HOME/);
});

test('it says which one is missing', () => {
  const windows = computer('win32', { 'Local/Android/Sdk/platform-tools/adb.exe': '', 'Program Files/dotnet/packs/Microsoft.Android.Sdk.Windows/36.1.2/tools/bundletool.jar': '', 'Program Files/dotnet/packs/Microsoft.Android.Sdk.Windows/35.0.9/tools/bundletool.jar': '' });
  assert.equal(findAdb(windows), join(windows.home, 'Local/Android/Sdk/platform-tools/adb.exe'));
  assert.equal(findBundletool(windows), join(windows.home, 'Program Files/dotnet/packs/Microsoft.Android.Sdk.Windows/36.1.2/tools/bundletool.jar'));
  const empty = computer('win32', {});
  assert.throws(() => findAdb(empty), /adb is missing/);
  assert.throws(() => findBundletool(empty), /bundletool\.jar is missing.*dotnet workload install/);
});
