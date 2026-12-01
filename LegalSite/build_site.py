#!/usr/bin/env python3
"""Generate localized Komopirates legal pages for every released game locale."""

from __future__ import annotations

import hashlib
import html
import json
import shutil
from pathlib import Path

from content import COMPANY, DOCUMENTS as KOREAN_DOCUMENTS, UI as KOREAN_UI
from translations import TERMS_REVISED_DATES, TRANSLATED_DOCUMENTS, UI_TRANSLATIONS
from translations_extra import EXTRA_DOCUMENTS
from privacy_live_overrides import PRIVACY_REVISED_DATES, PRIVACY_OVERRIDES

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parent
OUT = ROOT / "dist"
LANGUAGE_CATALOG = REPO / "Infrastructure/boss-season-domain/python/project_s_languages.json"
DOCUMENT_KINDS = ("privacy", "terms")

TRANSLATED_DOCUMENTS.update(EXTRA_DOCUMENTS)
UI_TRANSLATIONS["pt-PT"].update({
    "terms": "Termos de Utilização",
    "home_intro": "Consulte a Política de Privacidade e os Termos de Utilização.",
    "brand_subtitle": "Política de Privacidade · Termos de Utilização",
})
ADDRESS_LATIN = "93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea"


def load_languages() -> list[dict[str, object]]:
    catalog = json.loads(LANGUAGE_CATALOG.read_text(encoding="utf-8"))
    languages = [
        language
        for language in catalog["languages"]
        if language["code"] in catalog["releasedLanguageCodes"]
    ]
    if [language["code"] for language in languages] != catalog["releasedLanguageCodes"]:
        raise SystemExit("The language catalog's released code order does not match its language entries.")
    return languages


LANGUAGES = load_languages()
LOCALE_CODES = tuple(str(language["code"]) for language in LANGUAGES)
LANGUAGE_NAMES = {str(language["code"]): str(language["nativeName"]) for language in LANGUAGES}
UI = {
    **UI_TRANSLATIONS,
    "ko": {
        **KOREAN_UI["ko"],
        "name": "한국어",
        "language": "언어",
        "home_title": "법률 문서",
        "home_intro": "개인정보 처리방침과 이용약관을 확인하실 수 있습니다.",
        "brand_subtitle": "개인정보 처리방침 · 이용약관",
        "skip": "본문으로 건너뛰기",
        "home_aria": "법률 문서 홈",
        "documents_aria": "법률 문서",
        "contact": "문의",
        "page_kicker": "법률 문서",
        "not_found": "페이지를 찾을 수 없습니다",
        "not_found_message": "주소가 변경되었거나 올바르지 않습니다.",
        "back_home": "법률 문서 홈",
        "google_privacy_link": "Google 개인정보처리방침",
    },
}
DOCUMENTS = {
    "privacy": {"ko": KOREAN_DOCUMENTS["privacy"]["ko"]},
    "terms": {"ko": KOREAN_DOCUMENTS["terms"]["ko"]},
}
for locale, documents in TRANSLATED_DOCUMENTS.items():
    for kind, document in documents.items():
        DOCUMENTS[kind][locale] = document

# Keep privacy disclosures aligned with the Android live client. The source
# translations above predate Google sign-in, live Play billing, and UMP.
for locale, override in PRIVACY_OVERRIDES.items():
    document = DOCUMENTS["privacy"][locale]
    document["intro"] = override["intro"]
    sections = document["sections"]
    data_heading, data = sections[1]
    sections[1] = (data_heading, [data[0], data[1], override["sign_in"],
                                 override["purchases"], override["ads"], data[3]])
    provider_heading, providers = sections[2]
    sections[2] = (provider_heading, [providers[0], override["google_services"],
                                     providers[1], providers[2]])
    retention_heading, retention = sections[3]
    retention[2] = override["logs"]
    sections[3] = (retention_heading, retention)
    rights_heading, rights = sections[4]
    sections[4] = (rights_heading, [rights[0], override["age"]])


def esc(value: str) -> str:
    return html.escape(str(value), quote=True)


def route(locale: str, kind: str | None = None) -> str:
    if kind:
        return f"/{locale}/{kind}/"
    return f"/{locale}/"


def render_paragraph(value: str, ui: dict[str, str]) -> str:
    escaped = esc(value)
    url = "https://policies.google.com/privacy"
    link = f'<a href="{url}">{esc(ui["google_privacy_link"])}</a>'
    return escaped.replace(url, link)


def asset_name(name: str) -> str:
    payload = (ROOT / "src" / name).read_bytes()
    stem, extension = name.rsplit(".", 1)
    return f"{stem}.{hashlib.sha256(payload).hexdigest()[:12]}.{extension}"


def render_language_switcher(locale: str, kind: str, ui: dict[str, str]) -> str:
    options = "".join(
        f'<option value="{esc(code)}"{" selected" if code == locale else ""}>'
        f'{esc(LANGUAGE_NAMES[code])}</option>'
        for code in LOCALE_CODES
    )
    return (
        f'<label class="language-switcher"><span>{esc(ui["language"])}</span>'
        f'<select data-language-switcher data-kind="{esc(kind)}" '
        f'aria-label="{esc(ui["language"])}" autocomplete="off">{options}</select></label>'
    )


def render_site_footer(locale: str, kind: str, ui: dict[str, str], details: str) -> str:
    return (
        f'<footer class="site-footer"><div class="site-footer-details">{details}</div>'
        f'{render_language_switcher(locale, kind, ui)}</footer>'
    )


def render_doc(locale: str, kind: str, css: str, script: str) -> str:
    ui = UI[locale]
    document = DOCUMENTS[kind][locale]
    document_date = PRIVACY_REVISED_DATES[locale] if kind == "privacy" else ui["date"]
    links = []
    for nav_kind in DOCUMENT_KINDS:
        selected = ' aria-current="page"' if nav_kind == kind else ""
        links.append(
            f'<a class="nav-link" href="{route(locale, nav_kind)}"{selected}>'
            f'{esc(ui[nav_kind])}</a>'
        )
    sections = "".join(
        f'<section class="legal-section"><h2>{esc(heading)}</h2>'
        f'{"".join(f"<p>{render_paragraph(paragraph, ui)}</p>" for paragraph in paragraphs)}</section>'
        for heading, paragraphs in document["sections"]
    )
    brand = esc(COMPANY["brand_en"])
    email = esc(COMPANY["email"])
    address = esc(COMPANY["address"] if locale == "ko" else ADDRESS_LATIN)
    registered_name = esc(COMPANY["registered_name"] if locale == "ko" else f'{COMPANY["brand_en"]} (코모파이러츠)')
    revised_date = (f'\n      <p class="effective-date">{esc(TERMS_REVISED_DATES[locale])}</p>'
                    if kind == "terms" else "")
    return f'''<!doctype html>
<html lang="{esc(locale)}">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="description" content="{esc(document['title'])} — {brand}">
  <meta name="color-scheme" content="light">
  <title>{esc(document['title'])} — {brand}</title>
  <link rel="stylesheet" href="/assets/{esc(css)}">
  <script defer src="/assets/{esc(script)}"></script>
</head>
<body>
  <a class="skip-link" href="#main">{esc(ui['skip'])}</a>
  <header class="site-header">
    <a class="brand" href="{route(locale)}" aria-label="{esc(ui['home_aria'])}">
      <span class="brand-mark" aria-hidden="true">K</span>
      <span><strong>{brand}</strong><small>{esc(ui['brand_subtitle'])}</small></span>
    </a>
  </header>
  <main id="main" class="page-shell">
    <nav class="document-nav" aria-label="{esc(ui['documents_aria'])}">{''.join(links)}</nav>
    <article class="document-card">
      <div class="eyebrow">{brand} · {esc(ui['page_kicker'])}</div>
      <h1>{esc(document['title'])}</h1>
      <p class="effective-date">{esc(document_date)}</p>{revised_date}
      <p class="lead">{esc(document['intro'])}</p>
      <div class="rule"></div>
      {sections}
      <footer class="document-footer">
        <span>{registered_name} · {address}</span>
        <a href="mailto:{email}">{email}</a>
      </footer>
    </article>
  </main>
  {render_site_footer(locale, kind, ui, f'<a href="{route(locale)}">{brand}</a>')}
</body>
</html>
'''


def render_home(locale: str, css: str, script: str) -> str:
    ui = UI[locale]
    brand = esc(COMPANY["brand_en"])
    email = esc(COMPANY["email"])
    registered_name = esc(COMPANY["registered_name"] if locale == "ko" else f'{COMPANY["brand_en"]} (코모파이러츠)')
    address = esc(COMPANY["address"] if locale == "ko" else ADDRESS_LATIN)
    details = (
        f'<span>{registered_name}</span>'
        f'<span>{address}</span>'
        f'<span>{esc(ui["contact"])} <a href="mailto:{email}">{email}</a></span>'
    )
    return f'''<!doctype html>
<html lang="{esc(locale)}">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="description" content="{esc(ui['home_intro'])} — {brand}">
  <meta name="color-scheme" content="light">
  <title>{esc(ui['home_title'])} — {brand}</title>
  <link rel="stylesheet" href="/assets/{esc(css)}">
  <script defer src="/assets/{esc(script)}"></script>
</head>
<body>
  <a class="skip-link" href="#main">{esc(ui['skip'])}</a>
  <header class="site-header">
    <a class="brand" href="{route(locale)}" aria-label="{esc(ui['home_aria'])}">
      <span class="brand-mark" aria-hidden="true">K</span>
      <span><strong>{brand}</strong><small>{esc(ui['brand_subtitle'])}</small></span>
    </a>
  </header>
  <main id="main" class="home-shell">
    <div class="eyebrow">{brand}</div>
    <h1>{esc(ui['home_title'])}</h1>
    <p class="home-intro">{esc(ui['home_intro'])}</p>
    <nav class="home-document-list" aria-label="{esc(ui['documents_aria'])}">
      <a href="{route(locale, 'privacy')}"><span>01</span><strong>{esc(ui['privacy'])}</strong><span class="arrow" aria-hidden="true">↗</span></a>
      <a href="{route(locale, 'terms')}"><span>02</span><strong>{esc(ui['terms'])}</strong><span class="arrow" aria-hidden="true">↗</span></a>
    </nav>
  </main>
  {render_site_footer(locale, 'home', ui, details)}
</body>
</html>
'''


def render_404(css: str, script: str) -> str:
    locale = "ko"
    ui = UI[locale]
    body = (
        f'<main class="error-shell"><div class="brand-mark" aria-hidden="true">K</div>'
        f'<div class="eyebrow">{esc(COMPANY["brand_en"])}</div>'
        f'<h1>{esc(ui["not_found"])}</h1><p>{esc(ui["not_found_message"])}</p>'
        f'<a class="button" href="{route(locale)}">{esc(ui["back_home"])}</a></main>'
    )
    return f'''<!doctype html>
<html lang="{locale}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex,nofollow"><title>{esc(ui['not_found'])} — {esc(COMPANY['brand_en'])}</title>
<link rel="stylesheet" href="/assets/{esc(css)}"><script defer src="/assets/{esc(script)}"></script></head>
<body>{body}{render_site_footer(locale, 'home', ui, esc(COMPANY['brand_en']))}</body></html>'''


def render_markdown(locale: str, kind: str) -> str:
    ui = UI[locale]
    document = DOCUMENTS[kind][locale]
    document_date = PRIVACY_REVISED_DATES[locale] if kind == "privacy" else ui["date"]
    lines = [f"# {document['title']}", "", f"**{document_date}**", ""]
    if kind == "terms":
        lines.extend([f"**{TERMS_REVISED_DATES[locale]}**", ""])
    lines.extend([document["intro"], ""])
    for heading, paragraphs in document["sections"]:
        lines.extend([f"## {heading}", ""])
        for paragraph in paragraphs:
            lines.extend([paragraph, ""])
    lines.extend([
        "---",
        "",
        f"**{COMPANY['registered_name'] if locale == 'ko' else COMPANY['brand_en'] + ' (코모파이러츠)'} · {COMPANY['address'] if locale == 'ko' else ADDRESS_LATIN}**",
        "",
        f"{ui['contact']}: [{COMPANY['email']}](mailto:{COMPANY['email']})",
        "",
    ])
    return "\n".join(lines)


def validate_content() -> None:
    expected_locales = set(LOCALE_CODES)
    if set(UI) != expected_locales:
        raise SystemExit(f"UI language coverage mismatch: expected {sorted(expected_locales)}, got {sorted(UI)}")
    if set(TERMS_REVISED_DATES) != expected_locales or not all(TERMS_REVISED_DATES.values()):
        raise SystemExit("Terms revision date coverage mismatch.")
    if set(PRIVACY_REVISED_DATES) != expected_locales or set(PRIVACY_OVERRIDES) != expected_locales:
        raise SystemExit("Privacy update coverage mismatch.")
    for kind in DOCUMENT_KINDS:
        if set(DOCUMENTS[kind]) != expected_locales:
            raise SystemExit(
                f"{kind} language coverage mismatch: expected {sorted(expected_locales)}, got {sorted(DOCUMENTS[kind])}"
            )
        korean_sections = DOCUMENTS[kind]["ko"]["sections"]
        for locale in LOCALE_CODES:
            document = DOCUMENTS[kind][locale]
            if not document.get("title") or not document.get("intro"):
                raise SystemExit(f"Missing {kind} title or introduction for {locale}.")
            if len(document["sections"]) != len(korean_sections):
                raise SystemExit(f"{kind} section count differs from Korean for {locale}.")
            for index, ((_, korean_paragraphs), (_, translated_paragraphs)) in enumerate(
                zip(korean_sections, document["sections"]), start=1
            ):
                if len(korean_paragraphs) != len(translated_paragraphs):
                    raise SystemExit(f"{kind} section {index} paragraph count differs from Korean for {locale}.")


def main() -> None:
    validate_content()
    if set(DOCUMENTS) != set(DOCUMENT_KINDS):
        raise SystemExit("The public site must contain only privacy and terms documents.")
    if OUT.exists():
        shutil.rmtree(OUT)
    (OUT / "assets").mkdir(parents=True)
    css_name = asset_name("site.css")
    script_name = asset_name("site.js")
    shutil.copyfile(ROOT / "src" / "site.css", OUT / "assets" / css_name)
    shutil.copyfile(ROOT / "src" / "site.js", OUT / "assets" / script_name)

    for locale in LOCALE_CODES:
        home = render_home(locale, css_name, script_name)
        home_page = OUT / locale / "index.html"
        home_page.parent.mkdir(parents=True, exist_ok=True)
        home_page.write_text(home, encoding="utf-8")
        if locale == "ko":
            (OUT / "index.html").write_text(home, encoding="utf-8")
        for kind in DOCUMENT_KINDS:
            page = OUT / locale / kind / "index.html"
            page.parent.mkdir(parents=True, exist_ok=True)
            page.write_text(render_doc(locale, kind, css_name, script_name), encoding="utf-8")

    # Keep the original links already embedded in the mobile game's Settings screen.
    for kind in DOCUMENT_KINDS:
        legacy_page = OUT / kind / "index.html"
        legacy_page.parent.mkdir(parents=True, exist_ok=True)
        legacy_page.write_text(render_doc("ko", kind, css_name, script_name), encoding="utf-8")
    (OUT / "404.html").write_text(render_404(css_name, script_name), encoding="utf-8")

    legal_dir = REPO / "Docs" / "Legal"
    legal_dir.mkdir(parents=True, exist_ok=True)
    for locale in LOCALE_CODES:
        for kind, filename in (("privacy", "PrivacyPolicy"), ("terms", "TermsOfService")):
            (legal_dir / f"{filename}-{locale}.md").write_text(render_markdown(locale, kind), encoding="utf-8")
    print(
        f"Generated {len(LOCALE_CODES)} language home pages, "
        f"{len(LOCALE_CODES) * len(DOCUMENT_KINDS)} localized legal pages, Korean aliases, and 404 in {OUT}"
    )


if __name__ == "__main__":
    main()
