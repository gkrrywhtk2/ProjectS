# Komopirates Legal Copy — Internal Data-Flow Audit

Status: implementation evidence for the planned Korean store-release policy. This is not a legal review. It separates verified repository/AWS facts from release behavior that still needs production configuration.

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
- `Infrastructure/boss-season-domain/python/project_s_apple_iap.py`
- `Packages/manifest.json`
