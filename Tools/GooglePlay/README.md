# Google Play Android builds

## Version code policy

`versionCode` is a monotonically increasing integer for the Android package. Each build uses the previous highest version code uploaded to Google Play plus one. For the first upload of a new package, pass `0`.

```sh
bash Tools/GooglePlay/build.sh <highest uploaded Play version code> [dev|closed-test|production-live]
```

The build script rejects values above Google Play's `2,100,000,000` limit. A failed local build can be retried with the same previous Play version code; the script keeps each build attempt in a separate output folder. After an App Bundle has been uploaded, use its version code as the next build's previous code, even if its release is still a draft.

`versionName` (for example, `0.1.0`) is independent of `versionCode` and may remain the same across internal builds.

## Current Google Play baseline

Android testing uses the existing **closed testing** track by default. For the official LIVE package this is the existing `alpha` closed track; the DEV app uses its own DEV-backed closed track when available. Use an internal testing track only when explicitly requested. A Google Play account enrolled in internal testing cannot receive the app's closed testing build; check participation and the ongoing closed-test qualification before recommending a track change. See [Google's testing-track guidance](https://support.google.com/googleplay/android-developer/answer/9845334).

Version codes are tracked independently for each package. The DEV `0.1.0 (216559274)` build was available to internal testers on 2026-12-03. Always check the highest uploaded code, including drafts and processing builds, before choosing the next number. Use the saved profile command:

```sh
bash Tools/BuildProfiles/build.sh android-dev <highest uploaded DEV version code>
```
The `.dev` release AAB includes the backend and Google sign-in bridge. The saved DEV Web OAuth audience is read from `ProjectSettings/ProjectSGoogleOAuth.json`; a conflicting `PROJECT_S_DEV_GOOGLE_WEB_CLIENT_ID`, or missing or invalid configuration, fails the build. Confirm that audience matches the deployed DEV server and that Google Cloud has an Android OAuth client for the `.dev` package and each applicable Play signing certificate. A successful build alone does not establish that Google login works on a device.

DEV-backend Android builds stage Google's sample Android App ID and rewarded test ad unit **in the isolated build project**. The source project's production AdMob settings remain unchanged. Test ads exercise the ad flow but do not verify production ad serving or the production app's consent messages. See [Google test ads](https://developers.google.com/admob/unity/test-ads). DEV Play Billing also requires active DEV products, an authorized test account, a compatible DEV server configuration, and a newly enrolled DEV Android player. Existing DEV players are not automatically migrated to the new gem ledger. Do not infer end-to-end payment readiness from a successful build; confirm the account and test-payment indication on the device. [Play Billing test documentation](https://developer.android.com/google/play/billing/test)

If Unity reports a successful build but the outer build script stops before signing because its log check fails, the built `.dev` bundle can be signed without rebuilding:

```sh
bash Tools/GooglePlay/sign-existing-dev-aab.sh "Builds/GooglePlay/<build-folder>/ShootShootHeroDev.aab"
```

The production package is `com.komopirates.shootshoothero`. The legacy draft package `com.ninedragonsgames.shootshoothero` remains reserved in Play Console and is not used by this build. The legacy closed-test flavor uses the DEV backend and remains a release build without Unity's profiler/debug symbols:

```sh
bash Tools/GooglePlay/build.sh <highest uploaded production app version code> closed-test
```

The `production-live` flavor uses the production package and LIVE backend. It reads the saved LIVE Web OAuth audience from `ProjectSettings/ProjectSLiveGoogleOAuth.json`, rejects a conflicting `PROJECTS_GOOGLE_WEB_CLIENT_ID`, and keeps the production AdMob settings. Confirm the saved audience against the current LIVE server before release. The `closed-test` flavor uses the production package with the DEV backend and requires a DEV OAuth client registration for that package and its actual signing certificate. Its package-specific billing support must be verified separately. See [mobile build profiles](../../Docs/MobileBuildProfiles.md) for the preferred commands and their protections.

## Upload key storage

The upload keystore is `Builds/GooglePlay/keys/upload-key.p12`; its password is in the macOS login Keychain/Passwords item `ProjectS Google Play Upload` / `shootshoothero-dev-upload`. Both app package IDs use this upload certificate. The build script retrieves the password automatically when macOS allows command-line access; otherwise it asks for it with hidden terminal input. Do not commit the keystore or put its password in project files.

If the upload-key password is lost, create a replacement key, export its public PEM certificate, and submit an upload-key reset request in Play Console. Keep the previous keystore until Google approves the request. A local bundle can be prepared while the request is pending, but do not upload it until Play Console confirms the reset.
