# Komopirates legal-document site

The static site contains only Komopirates' Privacy Policy and Terms of Service. It has no admin area, account sign-in, contact form, analytics, advertising, or cookies. The language selector is placed in the footer and takes the reader to the same page type in the selected language.

## Languages and routes

The site follows the game's released language catalog: `de`, `en`, `es-419`, `fr`, `ja`, `ko`, `pt-BR`, `pt-PT`, `ru`, `th`, and `vi`. Each language has a home page and both legal documents. The root page and the original `/privacy/` and `/terms/` links remain Korean so the Settings buttons in the mobile game continue to work.

- Home: `/` or `/{locale}/`
- Privacy Policy: `/{locale}/privacy/`
- Terms of Service: `/{locale}/terms/`
- Korean links already embedded in the game: `/privacy/`, `/terms/`
- Korean source copy: `content.py`
- English, German, and Japanese copy: `translations.py`
- Other translated copy: `translations_extra.py`
- Generator and locale coverage checks: `build_site.py`
- Generated output: `dist/` (Git ignored)
- AWS template: `../Infrastructure/cloudformation/project-s-legal-site.yml`
- Deployment script: `../Infrastructure/scripts/deploy_legal_site.sh`

The translated documents preserve the Korean policy's data flow and section structure. They are language versions of the Korean documents, not separate legal reviews or jurisdiction-specific adaptations. The privacy copy now reflects the Android live sign-in, Google Play purchase, rewarded-ad consent, and currently verified AWS log-retention paths. Play Console age-group values and AdMob UMP message configuration still require account-side confirmation before public advertising begins.

## AWS deployment

The `project-s-legal-site` stack uses a private S3 bucket in Seoul and CloudFront. S3 reads are restricted to CloudFront Origin Access Control, and public bucket access is blocked. The site uses the CloudFront default domain because Komopirates does not have a custom domain.

Public URL: <https://d2wx9yigc6yy84.cloudfront.net>

```sh
aws sso login --profile easy-calendar-dev
PROJECT_S_AWS_PROFILE=easy-calendar-dev \
PROJECT_S_EXPECTED_ACCOUNT_ID=820697997074 \
PROJECT_S_LEGAL_PUBLICATION_APPROVED=YES \
bash Infrastructure/scripts/deploy_legal_site.sh
```

The game backend and the legal site are separate AWS services. The documents describe the current Android live-service source paths and verified live log-retention settings; they do not establish that AdMob consent messages or Play Console declarations are saved. Reconcile those account-side settings and account-deletion behavior with `Docs/Legal/DataFlowAudit-2026-11-15.md` before public advertising or release.
