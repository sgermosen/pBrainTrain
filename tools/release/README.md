# Making a version

What may never happen: somebody has the APK that was sent by hand, and cannot take the next version from Google Play, or takes it and loses the progress. Android takes a package for an update only when it has the same package id, the same certificate and a higher `versionCode`. These tools look after the three.

One build gives both files, signed with one key: the APK that is sent by hand and the bundle (`.aab`) for Google Play. Google Play signs what it delivers, so it gets that same key.

It takes Node 22, the .NET SDK with the workload `maui-android`, a JDK from 17 up and the Android build-tools from 35 up. The tools find them and say which one is missing.

## In order

`<keys>` is the folder of the key and `<versions>` the one where the versions are kept. Both are outside the repository. The variables `BRAINTRAIN_KEYS` and `BRAINTRAIN_RELEASES` can stand for them.

**1. The key, once in the life of the app.**

```bash
node tools/release/new-key.mjs --keys <keys> --name "CN=<you or your brand>, C=<country>"
```

It makes the keystore, writes in `<keys>/.env` what opens it and leaves a note that explains each file. Whoever has the app can read that name. Copy the folder to two places outside the computer before going on: without it nobody can update the app again.

**2. A version.** With everything committed:

```bash
node tools/release/build.mjs --keys <keys> --out <versions>
```

It runs the tests, builds (the long part: up to 20 minutes without a word), signs, looks at both files and keeps them in `<versions>/<name>-<code>/` with their checks, their SHA-256 and the log. Then it adds a line to `versions.json`: commit it. The id, the title and the name (`1.0.0`) come from `BrainTrain.App.csproj`; the code is the last one plus one, or `--code`.

**3. The rehearsal.** Before a version goes to anybody, make the one that would come after it and see the update happen, on an emulator without Google Play (an image «Google APIs»):

```bash
node tools/release/build.mjs --keys <keys> --out <versions> --rehearsal
node tools/release/rehearse.mjs --keys <keys> --serial emulator-5554 --apk <the .apk of the version> --aab <the .aab of the rehearsal>
```

Look at the two pictures that it leaves next to the `.aab`, and then delete the version of the rehearsal: in a phone, it would sit on the number of the real one.

From the second version on, rehearse also the update that people will get: `--apk` is the one of the version that they have, and `--aab` the new one.

**4. The key for Google Play, once.** In Play Console, before the first bundle: app signing, «Export and upload a key from Java keystore». That page gives `pepk.jar` and `encryption_public_key.pem`.

```bash
node tools/release/play-key.mjs --keys <keys> --pepk <pepk.jar> --pem <encryption_public_key.pem>
```

Upload the file that it makes. The SHA-256 that Google Play shows after that, for the certificate of the app signing key, has to be the one that the tool prints. **If it is another one, do not publish and send nothing by hand.**

**5. Out.** The `.aab` goes to Google Play and the `.apk` by hand. Both have the same number, and the next one that Google Play has is the first update of everybody.

To look again at a file, whenever you want: `node tools/release/check.mjs <file>`. It passes only if it is one of `versions.json`.

## What stops a version

| It stops when | Because |
|---|---|
| There are changes without a commit, or the repository changes meanwhile | The line of `versions.json` says which commit is inside. If somebody finds something wrong in their phone, that commit has to be what they have |
| The key is not there, or its certificate is not `ANDROID_KEY_SHA256` or that of the versions before | Signed with another key, nobody could take it as an update |
| The questions packed in the game are made up, or are not what the private repository says now, or that one has some without a commit | They do not live here (`content/README.md`), and the line of `versions.json` keeps the commit of theirs too |
| The code is not higher than all of `versions.json` | Whoever has the higher one would never get it. Google Play does not take a number twice either |
| `versions.json` is not in git, or `<versions>` has one that it does not know | Its number may be in a phone already |
| `game/index.html` has `<meta name="demo">` | The game would show a pretended shop and a button that skips days |
| `<versions>` or `<keys>` is inside the repository | It is public |

`--rehearsal` lets the changes, the key and the number go, marks the files with `REHEARSAL` and does not touch `versions.json`.

## What is looked at in each file

`release.json` holds what every version is built with (`properties`) and what it has to keep. When one of these changes because you want it to, change that file in the same commit.

| | Why |
|---|---|
| Package id, code, name, certificate, signature | They make it an update, and this one |
| Not the debug key, not `debuggable`, not only for tests, no traffic without encryption | It is a Release, and for everybody |
| `targetSdk` | Google Play asks for 36 or more |
| `minSdk`, processors, required features | A phone that is left out gets no more updates |
| Permissions | A library can bring a new one. The page of the store and its form about the data have to say the same |
| The activity that opens the app | With another name the icon disappears from the home screen of who updates. Unless `[Activity(Name = …)]` fixes it, .NET makes the name out of the namespace and the assembly, and it changes with them |
| The game, only with files of the commit and its questions, and without the line of the demo | What git ignores does not show as a change, and it would travel to every phone |
| Every library of 64 bits, aligned to 16 KB | The phones with pages of 16 KB do not start it, and Google Play turns it down |
| Size | Something big that got in by mistake |

A bundle is looked at through the APK that comes out of it, which is what people get.

## What the rehearsal does

It installs the APK, opens it, writes the progress of a player (`progress.json`: three days of play, saved by the first version) and closes it. Over that it installs what Google Play would send to that device: the pieces of the bundle, signed with the key. The installation, the certificate, the icon and the progress have to be the same, the map has to show it, and the app has to stay open. Then Android has to refuse the same version signed with another key, and the version of before. At the end it asks the app ten times what Android asks one that is slow to answer (`kill -3`): with .NET before 10.0.4 it closed by itself.

It neither takes away an app that was there (`--uninstall` allows it) nor touches a real phone (`--real-phone` does). A real phone, unlocked, and an emulator with Google Play let nobody write that progress: there it asks you to play a station and press Enter (from a terminal or through a pipe), and compares what the map says.

It cannot prove that Google signs with that key: for that is the SHA-256 of step 4.

## The password

It is only in `<keys>/.env`. It goes to `keytool`, `jarsigner`, `apksigner` and `pepk.jar` in their environment: any program can read the command line of the others. .NET could sign too, but it makes the APK with `bundletool` and gives it the password that way, so here .NET builds without a key and these tools sign. `pepk.jar` only takes it as an argument, and `java/PlayKey.java` hands it over from the inside.

## Tests

```bash
cd tools/release && node --test
```

They need neither Java nor a device. One of them opens `progress.json` with the game of now: if it fails, a player would lose something with the next version.
