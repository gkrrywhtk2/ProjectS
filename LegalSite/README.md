# Komopirates legal-document site

The static site contains Komopirates' Privacy Policy, Terms of Service, and a public AdMob seller declaration. It has no admin area, account sign-in, contact form, analytics, advertising, or cookies. The language selector is placed in the footer and takes the reader to the same page type in the selected language.

## Languages and routes

The site follows the game's released language catalog: `de`, `en`, `es-419`, `fr`, `ja`, `ko`, `pt-BR`, `pt-PT`, `ru`, `th`, and `vi`. Each language has a home page and both legal documents. The root page and the original `/privacy/` and `/terms/` links remain Korean so the Settings buttons in the mobile game continue to work.

- Home: `/` or `/{locale}/`
- Privacy Policy: `/{locale}/privacy/`
- Terms of Service: `/{locale}/terms/`
- Korean links already embedded in the game: `/privacy/`, `/terms/`
- AdMob seller declaration: `src/app-ads.txt` is copied to `/app-ads.txt` at the domain root, shared by every language. The deployment script excludes this file from HTML synchronization and uploads it separately as `text/plain`.
- Current Korean articles and effective date: `revision_ko.py`
- Ten translations, localized dates and navigation: `locales/{code}.json`
- Company details and shared interface labels: `content.py` and `translations.py`
- Formatting, common link destinations and validation: `edition.py`
- Static site generator: `build_site.py`
- AWS template: `../Infrastructure/cloudformation/project-s-legal-site.yml`
- Deployment script: `../Infrastructure/scripts/deploy_legal_site.sh`

## December 12, 2026 edition

Each translation follows the Korean text, including its Korean legal references.
Country-specific legal review is outside the scope of the translations.
The old article data in `content.py`, `translations.py`, `translations_extra.py`
and `privacy_live_overrides.py` belongs to the previous edition. The builder
uses complete articles from the new edition and never patches paragraphs by position.

From the repository root, run:

```sh
python3 -B LegalSite/build_site.py
python3 -B LegalSite/preview_revision.py
```

The first command writes the website to `LegalSite/dist/` and current Markdown to
`Docs/Legal/`. The second uses the same content to create dated Markdown under
`Docs/Legal/Revisions/` and a local review site under `LegalSite/preview/`.
Open `LegalSite/preview/2026-12-12/index.html` to review all languages offline.
Neither command uploads files. See the [publication notes](../Docs/Legal/Revisions/2026-12-12/README.md).

Use one paragraph per array entry and retain the same section and paragraph
order as the Korean source. Keep `@mail`, `@address`, Markdown emphasis and link
keys such as `play` in the corresponding paragraphs. Links to the
Korean support and policy resources are shared. Both builds validate locale
coverage, dates, paragraph counts, emphasis, links and numeric references.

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

The backend and legal site are deployed separately. Before publishing, confirm
the actual platform configuration, notices to existing players, consent flows,
and store disclosures against the current publication notes.
