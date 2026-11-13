# Google Play Android builds

## Version code policy

`versionCode` is a monotonically increasing integer for the Android package. Each build uses the previous highest version code uploaded to Google Play plus one. For the first upload of a new package, pass `0`.

```sh
bash Tools/GooglePlay/build.sh <highest uploaded Play version code> [dev|closed-test|production-live]
```

The build script rejects values above Google Play's `2,100,000,000` limit. A failed local build can be retried with the same previous Play version code; the script keeps each build attempt in a separate output folder. After an App Bundle has been uploaded, use its version code as the next build's previous code, even if its release is still a draft.

`versionName` (for example, `0.1.0`) is independent of `versionCode` and may remain the same across internal builds.

## Current Google Play baseline

Version codes are tracked independently for each package. The first internal test App Bundle currently uploaded for `com.ninedragonsgames.shootshoothero.dev` has version code `216559269`. The next dev build should therefore use:

```sh
bash Tools/GooglePlay/build.sh 216559269
```
This produces version code `216559270`. The `.dev` release AAB includes the internal-tester networking define, so the guest handshake is active in the Play-installed build while it continues to use the dev backend. Future uploads should always use the newest version code displayed in Play Console as the input.

If Unity reports a successful build but the outer build script stops before signing because its log check fails, the built `.dev` bundle can be signed without rebuilding:

```sh
bash Tools/GooglePlay/sign-existing-dev-aab.sh "Builds/GooglePlay/<build-folder>/ShootShootHeroDev.aab"
```

The new production package `com.komopirates.shootshoothero` starts at version code 1. The legacy draft package `com.ninedragonsgames.shootshoothero` remains reserved in Play Console and is not used by this build. Its first closed-test build uses the dev backend and a narrowly scoped scripting define to enable the current internal-tester networking code. It remains a release build without Unity's profiler/debug symbols:

```sh
bash Tools/GooglePlay/build.sh 0 closed-test
```

When the server-authoritative economy migration is complete, a live production build can be requested with `production-live`. The build identity processor currently blocks that flavor until the migration is explicitly cleared.

## Upload key storage

The upload keystore is `Builds/GooglePlay/keys/upload-key.p12`; its password is in the macOS login Keychain/Passwords item `ProjectS Google Play Upload` / `shootshoothero-dev-upload`. Both app package IDs use this upload certificate. The build script retrieves the password automatically when macOS allows command-line access; otherwise it asks for it with hidden terminal input. Do not commit the keystore or put its password in project files.

If the upload-key password is lost, create a replacement key, export its public PEM certificate, and submit an upload-key reset request in Play Console. Keep the previous keystore until Google approves the request. A local bundle can be prepared while the request is pending, but do not upload it until Play Console confirms the reset.
