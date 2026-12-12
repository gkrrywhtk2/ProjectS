# Shoot Shoot Hero — Privacy Policy

**Effective date: December 12, 2026**

Komopirates (“we”) processes personal data to identify Shoot Shoot Hero accounts and save progress. Section 1 explains initial consent. Later sections cover account linking, payments, ads and support separately.

## 1. Consent to collection and use at startup

**Purposes** include creating a guest account, checking login status, saving and restoring progress, currency and items, and providing profiles and rankings.

**Data collected** includes guest identifiers, player ID (UID), authentication and connection session IDs, display name, profile icon, language and region settings, progress and rewards. Records cover tutorials, stages, heroes, runes, skills, currency, items, rewards claimed and rankings.

**We retain and use this information while the account exists.** A 7-day grace period precedes deletion. On withdrawal of consent, we stop consent-based processing and promptly destroy data without another retention basis. See Section 9 for legally retained records and other exceptions.

**You may refuse consent.** Refusal prevents authentication and server saves, so **you cannot start the game.** You choose separately whether to link accounts, buy products or contact support. See Section 5 for ad privacy choices.

In Korea, players under 14 should review the legal representative consent requirements in Section 13 before consenting.

This processing relies on consent under Article 15(1)1 of Korea’s Personal Information Protection Act (PIPA). Below we distinguish contractual and legal obligations from processing requiring separate consent.

## 2. Connection and public profile data

For compatibility, connections, session continuity, concurrent access control and transmission errors, we process platform (iOS/Android), app version and build, device model, connection time, country or region code, network data such as IP address and request results as necessary to deliver the service under PIPA Article 15(1)4.

The server may infer a country code from the request IP. The lookup function itself does not store the IP address. Operational logs and ad network data are described below.

Other players may see your display name, icon, rank and score in profiles or rankings. Avoid contact details, real names, addresses or other identifying information in names.

Your device stores language, login status and versions of accepted terms and privacy consent for future sessions. Uninstalling or replacing the device alone does not delete the server account or withdraw consent.

## 3. Google or Apple linking and sign-in

On request, we process information needed to authenticate an external account and continue your game under PIPA Article 15(1)4. Without linking, switching devices or recovery using that login may be difficult.

For Google sign-in the app sends us a Google ID token, which may contain an email address alongside the unique Google identifier. After verification we link the identifier’s hash. We do not keep the original ID token, email or name as game account data.

For Apple sign-in the app sends us Apple’s identity token and authorization code. After verification we link the hashed Apple identifier. We may retain an encrypted refresh token to revoke authorization on closure.

We retain linking details as needed to maintain or remove the link. Secure device storage such as iOS Keychain may hold login information. Unneeded sessions expire or are invalidated. At closure we delete linking records and carry out necessary authorization revocations.

## 4. Purchases, delivery, restoration and refunds

We connect UIDs with store transactions to verify requested purchases, deliver or restore products and prevent duplicate grants and refund errors under PIPA Article 15(1)4. Game servers receive no payment card or bank account numbers.

For Google Play we check purchase token, package name, product and order IDs, account-linking value, purchase time and status. Pending tokens may be temporarily stored on the device. After verification the server records a token hash. Original tokens awaiting gem purchase consumption are encrypted and removed from the queue on completion.

For the Apple App Store we may process signed transactions, transaction and original transaction IDs, app and product IDs, time, status and the token linking a transaction to a game account. We also check store records for restores, refunds and reversals.

We record gem quantities, assignment, restoration or removal of ad-free benefits and refunds per transaction. We use them for verification and entitlement maintenance as needed. Statutory records follow Section 9.

## 5. Rewarded ads and privacy choices

The Android and iOS apps use Google’s User Messaging Platform (UMP) to check regional privacy requirements and whether ads may be requested. Consent data may refresh at launch or during ad preparation. Choices may be stored locally and signals sent to Google.

When permitted to request ads, Google Mobile Ads SDK may process IP address and inferred approximate location, device and advertising IDs, launches, interactions, impressions and views, performance and diagnostic data for delivery, measurement, analytics and fraud prevention. Data varies by system, settings and choices.

Where required, privacy choices appear before ad requests. When Google requires a way to revisit them, you can reopen these choices in game settings. Device privacy settings may also control advertising identifiers.

You can play without watching ads. Choices may change availability or prevent viewing and earning a particular reward. To deliver requested rewards and prevent duplicates we record reward type, claim time and count, and outcome in your progress.

## 6. Support and disputes

The support feature may prefill your UID in an email draft. If you send it we receive your address, UID, message and attachments. Opening the draft alone sends nothing.

We use only what is needed for replies, account verification, payment, recovery and disputes. Contract-related inquiries rely on PIPA Article 15(1)4 and statutory retention on Article 15(1)2. Insufficient details may prevent fulfillment.

We promptly destroy routine correspondence after replies and follow-up are complete. Dispute or legally required records remain only for the relevant purpose and period. Do not send passwords, payment numbers, full ID copies or others’ personal data.

## 7. Service providers and external services

We entrust authentication, requests, storage, logs and delivery of this site to Amazon Web Services (AWS), using Cognito, API Gateway, Lambda and DynamoDB among others. Game accounts and progress are primarily stored in Seoul, Korea. We define processing scope and safeguards and oversee providers.

We disclose personal data to third parties only when permitted, for example by law or separate consent. External login, store and ad services may exchange the information in Sections 3–5. Providers’ privacy policies also cover their own independent processing.

This site has no registration, contact forms, ads, analytics tools or cookies. AWS CloudFront may process IP, request time and path, and browser information to serve pages. Standard CloudFront access logging is disabled for this site.

## 8. International processing

Even with primary storage in Korea, external login, transaction verification, advertising or email may involve processing abroad, including in the United States. Encrypted internet connections may carry data on requests and notifications of results.

Google sign-in and Google Play may process authentication and transaction identifiers from Sections 3–4 during authentication, verification, recovery or refunds. UMP and Google Mobile Ads may process Section 5 data during consent updates, requests and impressions. Gmail may process Section 6 data for email delivery and storage. See [Google’s privacy policy and contact information](https://policies.google.com/privacy?hl=ko).

Apple sign-in and the App Store may process the authentication and transaction data in Sections 3–4 when authenticating or unlinking accounts, verifying or restoring purchases or handling refunds. See [Apple’s privacy policy and contacts](https://www.apple.com/kr/legal/privacy/) for its own processing and retention.

For transfers abroad we follow PIPA Article 28-8. Where separate consent is required, before obtaining it we disclose data, country, timing, method, recipient and contact information, purpose, retention and use period, and how refusal works and its effects.

You can decline linking, purchases or separate consent when requested. Related account, payment or advertising features may then be unavailable. To stop ongoing processing or withdraw consent contact [komopirates@gmail.com](mailto:komopirates@gmail.com).

## 9. Retention and statutory records

We retain accounts, profiles, progress, rewards and rankings while accounts exist and delete them under Section 10. We segregate legally retained records for their prescribed purposes only.

Under Article 6 of Korea’s consumer protection law on electronic commerce and Article 6 of its Enforcement Decree, applicable retention periods are 5 years each for contracts and withdrawals and for payment and supply records, 3 years for consumer complaints and disputes, and 6 months for display and advertising records. PIPA Article 15(1)2 applies.

Automatic deletion occurs after 14 days for production guest authentication API logs, 90 days for boss season API logs and 30 days for Google Play purchase job logs. We separately review temporary diagnostic logs without automatic expiry and delete them when no longer needed for diagnosis.

To prevent unintended reconnection or relinking of deleted accounts, we may retain minimal identifiers and closure timestamps separately from progress. We use them only to prevent reconnection and abuse and destroy them when unnecessary.

## 10. Request deletion of a Shoot Shoot Hero account

Choose account deletion in Settings under Account and follow the instructions. You may also email us if you uninstalled the app or cannot sign in.

**For email deletion requests**, send “Shoot Shoot Hero account deletion request” to [komopirates@gmail.com](mailto:komopirates@gmail.com) with your UID if known. Otherwise provide details such as the linked sign-in method so we can guide you through verification. Never send passwords or verification codes.

After verification and registration a 7-day grace period applies. **Logging back into the same account during that period cancels deletion.** Uninstalling or logging out of an external account alone does not request deletion.

Afterward we begin deleting the account, links, profile, progress and rankings. Deleted records and currency cannot be restored. Separate Section 9 records and records independently managed by stores and account providers are handled separately.

Contact the above email for delays or confirmation. We explain available status and results. Google or Apple accounts themselves remain. You can separately request a refund under Section 9 of the Terms.

## 11. Destruction and security

Once retention expires or purposes are met, we identify unnecessary data, separate legally required records and promptly destroy the rest. We erase electronic records irreversibly and shred or incinerate paper records where applicable.

Access to accounts and operational information is limited by job need. We use encryption and access controls for server communications and cloud storage and review permissions and operational settings.

## 12. Rights of players and representatives

You, your legal representative or an authorized agent can request access, correction, deletion, suspension or withdrawal of consent via [komopirates@gmail.com](mailto:komopirates@gmail.com). Specify the request and data. We ask only for the minimum evidence of identity or authority.

Withdrawal of consent and closure can be requested separately. Withdrawing consent for essential authentication and storage may prevent continued play. You can also change ad choices under Section 5.

We respond within statutory periods. If legal retention or other reasons prevent full compliance, we explain the scope, grounds and appeal procedure. Request reconsideration through the same channel.

## 13. Children

The game is for ages 13 and up. The app currently neither collects birth dates nor verifies age, and has no in-app process for verifying a representative’s consent.

In Korea, 13-year-olds are children under 14. Where consent is required for processing, a legal representative must consent and that consent must be verified. Neither a store rating nor the child’s own confirmation suffices.

Please wait until required verification is complete before registering. If you suspect processing without proper consent, notify [komopirates@gmail.com](mailto:komopirates@gmail.com). We investigate and take necessary steps such as stopping processing or deleting data.

## 14. Privacy contact and remedies

The controller is Komopirates, 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea. Send privacy inquiries and rights requests to [komopirates@gmail.com](mailto:komopirates@gmail.com).

In Korea contact the [Privacy Infringement Report Center](https://privacy.kisa.or.kr/) (118 without area code) for advice or reports, or the [Personal Information Dispute Mediation Committee](https://www.kopico.go.kr/) (1833-6972) for mediation.

## 15. Policy updates

If laws, services or processing change, we publish revisions and their effective date here. We announce material effects on rights in advance, including in-game, and seek any additional consent before changed processing begins.

---

**Komopirates (코모파이러츠) · 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea**

Contact: [komopirates@gmail.com](mailto:komopirates@gmail.com)
