import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readBadging, readManifest, readTree } from '../lib/package.mjs';

const BADGING = `package: name='com.example.train' versionCode='7' versionName='1.2.0' platformBuildVersionName='16' platformBuildVersionCode='36' compileSdkVersion='36' compileSdkVersionCodename='16'
minSdkVersion:'24'
targetSdkVersion:'36'
uses-permission: name='android.permission.VIBRATE'
uses-permission: name='android.permission.INTERNET'
uses-permission: name='android.permission.READ_MEDIA' maxSdkVersion='32'
uses-permission-sdk-23: name='android.permission.CAMERA'
application-label:'Train'
application: label='Train' icon='res/mipmap-anydpi-v26/appicon.xml'
launchable-activity: name='com.example.train.MainActivity'  label='Train' icon=''
feature-group: label=''
  uses-feature: name='android.hardware.faketouch'
  uses-implied-feature: name='android.hardware.faketouch' reason='default feature for all apps'
  uses-feature-not-required: name='android.hardware.camera'
main
supports-screens: 'small' 'normal' 'large' 'xlarge'
densities: '160' '240'
native-code: 'x86_64' 'arm64-v8a'
`;

const attribute = (name, value) => `A: http://schemas.android.com/apk/res/android:${name}(0x01010003)=${value}`;
const text = (value) => `"${value}" (Raw: "${value}")`;
const LAUNCHER = `            E: intent-filter (line=50)
                E: action (line=51)
                  ${attribute('name', text('android.intent.action.MAIN'))}
                E: category (line=52)
                  ${attribute('name', text('android.intent.category.LAUNCHER'))}`;

/** @param app lines of the element of the app @param more activities after the first one */
const manifest = (app = '', more = '') => readManifest(readTree(`N: android=http://schemas.android.com/apk/res/android (line=8)
  E: manifest (line=8)
    A: package="com.example.train" (Raw: "com.example.train")
      E: uses-permission (line=10)
        ${attribute('name', text('android.permission.INTERNET'))}
      E: application (line=37)
        ${attribute('label', text('Train = (Raw: "Train")'))}
        ${app}
          E: activity (line=40)
            ${attribute('name', text('com.example.train.Other'))}
              E: intent-filter (line=41)
                  E: action (line=42)
                    ${attribute('name', text('android.intent.action.MAIN'))}
          E: activity (line=49)
            ${attribute('theme', '@0x7f110142')}
            ${attribute('name', text('com.example.train.MainActivity'))}
${LAUNCHER}
${more}`));

test('it understands what aapt2 says of a package', () => {
  assert.deepEqual(readBadging(BADGING), {
    id: 'com.example.train', code: 7, name: '1.2.0', minSdk: 24, targetSdk: 36,
    permissions: ['android.permission.CAMERA', 'android.permission.INTERNET', "android.permission.READ_MEDIA maxSdkVersion=32", 'android.permission.VIBRATE'],
    features: ['android.hardware.faketouch'], abis: ['arm64-v8a', 'x86_64'],
  });
  assert.equal(readBadging("package: name='a.b' versionCode='1' versionName='1'\nsdkVersion:'21'\n").minSdk, 21, 'the older aapt2 said it with other words');
});

test('only an activity that opens from the home screen has an icon there', () => {
  assert.deepEqual(manifest().launchers, ['com.example.train.MainActivity']);
  const alias = (enabled) => `          E: activity-alias (line=60)
            ${attribute('name', text('com.example.train.Second'))}
            ${enabled}
${LAUNCHER}`;
  assert.deepEqual(manifest('', alias('')).launchers, ['com.example.train.MainActivity', 'com.example.train.Second']);
  assert.deepEqual(manifest('', alias(attribute('enabled', 'false'))).launchers, ['com.example.train.MainActivity']);
});

test('what the manifest leaves open is seen, and what it closes is not a complaint', () => {
  const closed = { debuggable: false, testOnly: false, cleartext: false };
  const flags = (app) => { const { launchers, ...rest } = manifest(app); return rest; };
  assert.deepEqual(flags(), closed);
  assert.deepEqual(flags(['debuggable', 'testOnly', 'usesCleartextTraffic'].map((name) => attribute(name, 'false')).join('\n        ')), closed);
  assert.deepEqual(flags(attribute('debuggable', 'true')), { ...closed, debuggable: true });
  assert.deepEqual(flags(attribute('testOnly', '0xffffffff')), { ...closed, testOnly: true });
  assert.deepEqual(flags(attribute('usesCleartextTraffic', 'true')), { ...closed, cleartext: true });
  assert.deepEqual(flags(attribute('networkSecurityConfig', '@0x7f140003')), { ...closed, cleartext: true });
});
