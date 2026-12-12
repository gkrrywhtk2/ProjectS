"""Export the current 11-language edition as standalone local HTML and Markdown."""

from __future__ import annotations

from build_site import (
    DOCUMENTS, DOCUMENT_KINDS, EFFECTIVE_DATE, LANGUAGE_NAMES, LOCALE_CODES,
    REPO, ROOT, UI, esc, render_markdown, render_sections, validate_content,
)

FILES = {"terms": "TermsOfService", "privacy": "PrivacyPolicy"}


def filename(locale: str, kind: str) -> str:
    return f"{kind}.html" if locale == "ko" else f"{kind}-{locale}.html"


def html_page(lang: str, title: str, body: str) -> str:
    css = (ROOT / "src/site.css").read_text(encoding="utf-8")
    return f"""<!doctype html>
<html lang="{esc(lang)}"><head>
<meta charset="utf-8">
<meta name="robots" content="noindex,nofollow">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{esc(title)} · Komopirates</title>
<style>{css}
.doc-links {{display:flex;gap:10px;flex-wrap:wrap;font-size:14px;margin:18px 0}}
.doc-links a {{padding:5px 10px;color:#085891;background:#eaf4fc;border-radius:6px}}
</style></head>
<body><main id="main" class="page-shell">{body}</main></body></html>
"""


def preview(locale: str, kind: str) -> str:
    ui = UI[locale]
    doc = DOCUMENTS[kind][locale]
    tabs = "".join(
        f'<a class="nav-link" href="{filename(locale, key)}"'
        + (' aria-current="page"' if key == kind else "") + f'>{esc(ui[key])}</a>'
        for key in FILES
    )
    languages = "".join(
        f'<a lang="{code}" href="{filename(code, kind)}">{esc(LANGUAGE_NAMES[code])}</a>'
        for code in LOCALE_CODES if code != locale
    )
    return html_page(locale, doc["title"], f"""
<nav class="document-nav" aria-label="{esc(ui['documents_aria'])}">{tabs}</nav>
<article class="document-card">
<div class="eyebrow"><a href="index.html">Komopirates · {esc(ui['page_kicker'])}</a></div>
<h1>{esc(doc['title'])}</h1>
<p class="effective-date"><time datetime="{EFFECTIVE_DATE}">{esc(ui['date'])}</time></p>
<p class="lead">{esc(doc['intro'])}</p>
{render_sections(kind, doc, ui)}
<nav class="doc-links" aria-label="{esc(ui['language'])}">{languages}</nav></article>
""")


def main() -> None:
    validate_content()
    markdown = REPO / "Docs/Legal/Revisions" / EFFECTIVE_DATE
    out = ROOT / "preview" / EFFECTIVE_DATE
    for folder in (markdown, out):
        folder.mkdir(parents=True, exist_ok=True)
    title = "Shoot Shoot Hero · 법률 문서"
    index = [f'<article class="document-card"><h1>{title}</h1><p>{esc(UI["ko"]["date"])}</p>']
    for locale in LOCALE_CODES:
        index.append(f'<h2 lang="{locale}">{esc(LANGUAGE_NAMES[locale])}</h2><nav class="doc-links" lang="{locale}">')
        for kind in DOCUMENT_KINDS:
            name = filename(locale, kind)
            index.append(f'<a href="{name}">{esc(UI[locale][kind])}</a>')
            (markdown / f"{FILES[kind]}-{locale}.md").write_text(render_markdown(locale, kind), encoding="utf-8")
            (out / name).write_text(preview(locale, kind), encoding="utf-8")
        index.append("</nav>")
    index.append("</article>")
    (out / "index.html").write_text(html_page("ko", title, "".join(index)), encoding="utf-8")
    print(f"Local previews: {out / 'index.html'}")


if __name__ == "__main__":
    main()
