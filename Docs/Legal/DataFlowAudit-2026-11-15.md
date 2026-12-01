# Komopirates Legal Copy — Internal Data-Flow Audit

Status: implementation evidence for the Korean legal documents and Android Google Play release. This is not a legal review. It separates verified repository/AWS facts from Play Console and AdMob settings that still need confirmation.

## Confirmed company and service details

- User-provided business name: `코모파이러츠` (`Komopirates`).
- User-provided address: `경기도 남양주시 호평로93`.
- Privacy and general inquiry email: `komopirates@gmail.com`.
- User-selected scope: the planned store release. The public legal site initially contains Korean only and only the privacy policy and terms of service.
- User-supplied store age rating: Everyone 3+. A store rating alone does not establish whether the game is directed to children.

## Verified application data flows

| Area | Evidence | Policy implication |
| --- | --- | --- |
| Guest account | `CognitoGuestCredentialProvider` creates an unauthenticated Cognito identity and stores the identity ID in `PlayerPrefs`; server bootstrap returns a `playerId`. | Describe guest identity and server player ID. Device deletion can remove the local key needed to recover a guest account. |
| Profile and game state | Snapshot and API models cover display name, profile icon, language/region, progression, currency, items, heroes, runes, skills, reward claims, and ranking records. Ranking endpoints expose selected profile fields and scores to other players. | Describe these categories and the public profile/ranking function. |
| Request metadata | `ProjectSClientPlatform` sends platform, client version/build, environment, device model, and region. The server records login metadata. | Describe operational metadata and IP-derived country lookup. The country lookup code itself returns a country code and does not retain the source IP. |
| Server and logs | Current templates use AWS Cognito, API Gateway, Lambda, and DynamoDB in `ap-northeast-2`. The dev guest CRUD Lambda log group has 14-day retention. | A 14-day log-retention statement matches dev. The production stack must keep the same setting before the public app uses this policy. |
| Rewarded advertising | Google Mobile Ads Unity SDK 11.6.0 is present and `RewardedAdPipeline` requests and shows rewarded ads. Current app and unit IDs are Google's sample test IDs. | Describe SDK data flow for the planned ad-supported release; verify the actual AdMob account, ad units, mediation and SDK version before store submission. |
| Ad consent | No game-script calls to UMP consent update/forms, `CanRequestAds`, or privacy-options entry point were found. UMP platform assemblies are linked. | The policy describes guardian consent where required; the store release must implement any required age, consent, child-directed and privacy-choice behavior. |
| External sign-in and purchases | Apple/Google sign-in code and Apple signed-purchase verification exist, but the inspected CloudFormation stack enables these only for dev. The Unity manifest does not include Unity IAP; the Apple verifier is set for the dev sandbox. | Do not claim external sign-in or in-app purchases are enabled at launch unless their production flows are completed and disclosed. The current Terms describe future paid content conditionally. |
| Account deletion | `AccountWithdrawalView` and backend deletion code support a seven-day grace period. The CloudFormation condition enables the deletion endpoint only for `dev`; cleanup removes player/ranking/directory/provider mappings, while minimal retired identity/player markers may remain. | Seven days is confirmed for dev only. The live app must enable and verify the same flow before the policy's deletion promise applies. |

## AWS account and release state checked on 2026-11-15

- AWS SSO profile `easy-calendar-dev` authenticated successfully to account `820697997074`, region `ap-northeast-2`.
- The account has ProjectS `dev` stacks and no ProjectS live game stack. The existing CloudFront distribution is the dev admin portal.
- `Assets/Resources/ProjectSBackendSettings.asset` points mobile builds to dev. The live identity pool ID and API endpoint are empty.
- `ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady` currently blocks live player builds until gameplay writes are migrated to server-authoritative commands.
- The legal site uses a dedicated private S3 bucket and CloudFront distribution, separate from the admin portal and game backend. The site template does not enable CloudFront standard access logs, cookies, analytics, a contact form, or third-party assets. CloudFront still processes request metadata to deliver pages.

## Before the game is submitted to stores

1. Compare the release binary and CloudFormation production stacks with the categories and providers above. Update this policy before enabling any additional SDK, login, purchase, analytics, crash-reporting, push, chat, or support feature.
2. Configure production AdMob IDs and verify the exact Google processing/transfer details and consent behavior. The current Unity settings contain test IDs, not the production account's settings.
3. Decide the intended child audience and implement any required guardian-consent and ad-treatment flows. The store rating of 3+ is not a substitute for those decisions.
4. Enable and verify live account deletion, its seven-day grace period, retained tombstones, backups, and production log-retention settings before treating the published deletion promise as live behavior.
5. Confirm the full mailing address and whether a named privacy officer/contact should be displayed. The currently supplied contact details are used in the Korean pages.

## Repository evidence paths

- `Assets/Resources/ProjectSBackendSettings.asset`
- `Assets/Resources/RewardedAdSettings.asset`
- `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`
- `Assets/Scripts/PlayerData/Remote/CognitoGuestCredentialsProvider.cs`
- `Assets/Scripts/PlayerData/Remote/ProjectSClientPlatform.cs`
- `Assets/Scripts/UI/RewardedAdPipeline.cs`
- `Assets/Scripts/UI/SettingUI/AccountWithdrawalView.cs`
- `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`
- `Infrastructure/boss-season-domain/python/project_s_country.py`
- `Infrastructure/boss-season-domain/python/project_s_account_withdrawal.py`

## Addendum — local Android live-source review on 2026-11-27

This addendum records the current local repository only. It does not verify the built AAB, Play Console answers, AdMob messages, or deployed AWS configuration.

- The local Unity project references Google Mobile Ads Unity Plugin `11.6.0`. Its Android dependencies declare Google Mobile Ads SDK `25.5.0` and UMP `4.0.0`. UMP is present as a plugin dependency, but the game currently has no UMP consent update, consent form, `CanRequestAds()`, or privacy-options call.
- `RewardedAdPipeline.Prepare()` initializes Mobile Ads and calls `RewardedAd.Load()` with a default `AdRequest`. `RewardedAdButton` and the skill reroll adapter can call `Prepare()` automatically when their existing eligibility checks pass. There is no consent gate or child-age request configuration in this path.
- Android Google authentication sends an identity token to the game API for signature, audience, and nonce verification. The server uses a digest of the Google subject for account mapping; the checked server path does not persist the raw identity token or Google email/name claims.
- The live Android Google Play purchase path journals a purchase token on the device for recovery, submits it and the package name to the server, verifies the purchase through Google Play Developer API, records a token hash plus product/order/grant state, and keeps the raw token encrypted for pending consumption. Google Play handles the payment instrument; the game does not receive card or bank details.
- The current Data Safety draft previously saved in Play Console declares approximate location, name, email, user IDs, purchase history, app interactions, other actions, crash logs, diagnostics, performance data, and device/other IDs. Its sharing answers disclose approximate location, app interactions, diagnostics/performance, and device/other IDs to SDK providers. The public policy must describe the Google sign-in token's transient authentication use, the Play transaction data used for verification/consumption/refund handling, and UMP/GMA processing before that draft is submitted.
- The local Play target-audience choice includes children under 13 and older users. Google Play Families policy requires a neutral age-screening measure for a mixed audience, and child/unknown-age ad requests need child-safe treatment and a `G` maximum ad rating. The local code does not currently provide that age screen. The current Android Google Mobile Ads SDK dependency is newer than the minimum `19.0.0` Google AdMob version on Play's Families self-certified SDK list, but the current status should be checked again before release.

The dated 2026-11-15 observations above remain a snapshot of the repository and AWS checks made on that date; this addendum supersedes them only for the local code facts listed here.

## Implementation follow-up — local Android client and policy on 2026-11-27

This follow-up records local source changes made after the user selected a Play target audience that excludes children under 13. It does not establish that the target-audience change was saved in Play Console, that an AdMob privacy message is configured, or that the updated legal site is deployed.

- Added an Android launch-time UMP update and required-form flow. Every rewarded-ad initialization, load, and show path is gated by `ConsentInformation.CanRequestAds()`. The app applies Teen age-restricted treatment and a G maximum ad rating before Google Mobile Ads initialization. Consent flow completion is separate from ad permission so a later privacy-options choice can enable ads in the same session.
- Added a Settings privacy-options entry point that is shown and interactive only when UMP reports it is required. The label has fallback translations for the released game locales.
- Rebuilt the local legal-site output and policy Markdown for all 11 released locales. The updated text describes Google sign-in token verification and the hashed subject mapping, live Google Play purchase-token recovery and server verification/consumption records, Android UMP choices and ad processing, and the absence of an in-app age/guardian-consent verification flow.
- The saved Data Safety answers must still be reviewed against current SDK behavior. In particular, the draft declares crash logs although no Crashlytics, Sentry, or similar crash-reporting SDK was found in the checked package manifest and source paths. Confirm whether any platform or Play SDK transmission is included before changing that answer. Name/email are described in the policy only as possible transient ID-token claims; confirm the Android sign-in bridge's actual token scopes before final submission.
- Play Console shows the target-audience task as complete, but its dashboard does not expose the saved age groups. The user selected excluding children under 13; the saved value still needs to be opened and verified. This selection does not verify a user's age or satisfy South Korean requirements when processing a child's data requires guardian consent. The Korean Personal Information Protection Act requires guardian consent and verification for consent-based processing of under-14 children's data (Article 22-2); 13-year-olds may therefore need a separate compliant flow or exclusion from that processing.
- Read-only AWS checks on 2026-11-27 found current log retention of 14 days for live guest-authentication API logs, 90 days for the boss-season API, and 30 days for Google Play purchase workers. Separate temporary network/WIF probe log groups have no automatic expiration. The policy now discloses these service-specific periods and the probe-log cleanup gap.
- The local privacy-site build was generated; the dedicated site stack exists in AWS account `820697997074`, but this follow-up has not yet published the new pages. No Unity build, device test, AdMob UMP message configuration, or Play Console submission was performed.
- `Infrastructure/boss-season-domain/python/project_s_apple_iap.py`
- `Packages/manifest.json`
