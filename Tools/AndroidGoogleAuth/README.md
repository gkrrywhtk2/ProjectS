# Android Google authentication bridge (disabled preparation)

This is a standalone Android library source project. It is not under `Assets`
and is not packaged by ordinary builds or by the fixed-identity trial build.
`PROJECTS_ANDROID_GOOGLE_AUTH` gates the JNI adapter; no
`ProjectSAndroidGoogleAuth` Resources configuration is supplied by default.
Live authentication additionally requires the separate
`PROJECTS_INTERNAL_GOOGLE_BILLING_TEST` build mode. The existing fixed-identity
billing test and ordinary live build block remain.

The native bridge asks Credential Manager for a Google ID token using the
server's challenge nonce and Web OAuth client ID. The token is only forwarded
to the existing server authentication flow; it is not trusted locally. Session
state is encrypted using a per-install Android Keystore key. If restored app
data has no matching key, login must be repeated; the client must not create a
new guest in response to that failure. After fresh server-verified Google
authentication, the current session can be encrypted with a new key without
deleting other accounts' ciphertext or any purchase journals. Refresh retries
cannot replace a lost key.

In the Google trial, switching accounts requires a successful fresh Play
inventory query and no outstanding purchase for the current game account.
Orders identified as belonging to another game account are left untouched so
the owner can sign in again. Play's selected billing account and the game's
Google login are separate. Store callbacks are fenced to the session and store
instance that registered them.

Before any integration, separately complete and verify the server's live
Google session/subject authorization, tester eligibility, guest-to-account
migration and purchase ownership fencing. The existing live purchase handler
is guest-only. A feature define or OAuth configuration alone is not approval to
make live sign-in or purchases available. The current single-identity test
build must not be silently converted for multiple users.

The isolated `ProjectSInternalGoogleBillingBuild` stages this library and its
Gradle dependencies only into a temporary project copy, checks that the
configured Web client ID matches the explicitly supplied audience, then removes
the staged source and Resources file. A plain AAR does not embed the Maven
dependencies. Provision the Web OAuth client ID and Android OAuth client for
the production package and the certificate actually used to sign
Play-distributed APKs. Do not assume that certificate is the upload key.

Validation so far: standalone library and the isolated Android instrumented test
APK assembled with Android SDK 36. A separate Unity Android trial AAB was built
and inspected for its OAuth audience, live endpoint, native classes and absence
of the fixed-identity test resource. Android device execution, Credential Manager
UI, key persistence, cancellation, reinstall/re-login and account switching are
not yet verified. See [Credential Manager](https://developer.android.com/identity/sign-in/credential-manager-siwg-implementation)
and [Android client authentication](https://developers.google.com/android/guides/client-auth).
