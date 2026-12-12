"""Load complete, paragraph-aligned editions without the old positional overrides."""

from __future__ import annotations

import html
import json
import re
from datetime import date
from pathlib import Path

from content import COMPANY
from revision_ko import DATE_LABEL, DOCUMENTS as KOREAN_DOCUMENTS, EFFECTIVE_DATE

SOURCES = Path(__file__).parent / "locales"
ADDRESS_LATIN = "93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea"
LINK = re.compile(r"\[([^\]]+)\]\(((?:https://|mailto:)[^\s)]+)\)")
ANCHORS = {
    "terms": {7: "restore", 9: "refund", 12: "withdrawal"},
    "privacy": {1: "consent", 10: "delete-account", 12: "rights"},
}
URLS = {
    "play": "https://support.google.com/googleplay/answer/2479637?hl=ko",
    "apple": "https://support.apple.com/ko-kr/118223",
    "consumer": "https://www.kca.go.kr/odr/pg/ma/cnsutInfo.do",
    "google": "https://policies.google.com/privacy?hl=ko",
    "appleprivacy": "https://www.apple.com/kr/legal/privacy/",
    "kisa": "https://privacy.kisa.or.kr/",
    "kopico": "https://www.kopico.go.kr/",
}


def expand(text: str) -> str:
    email = COMPANY["email"]
    text = text.replace("@mail", f"[{email}](mailto:{email})").replace("@address", ADDRESS_LATIN)
    for key, url in URLS.items():
        text = text.replace(f"]({key})", f"]({url})")
    return text


def edition(locale: str, ui: dict) -> dict:
    if locale == "ko":
        ui.update(date=DATE_LABEL, contents="전체 목차", top="맨 위로",
                  shortcuts=["광고 제거·복원", "결제·환불", "회원 탈퇴", "필수 동의 안내", "계정 삭제 요청", "동의 철회"])
        return KOREAN_DOCUMENTS
    source = json.loads((SOURCES / f"{locale}.json").read_text(encoding="utf-8"))
    ui.update({key: source[key] for key in ("date", "contents", "top", "shortcuts")})
    result = {}
    for kind in ANCHORS:
        doc = source[kind]
        sections = []
        for number, (heading, body) in enumerate(doc["sections"], 1):
            prefix = f"第{number}条 " if (locale, kind) == ("ja", "terms") else f"{number}. "
            sections.append((prefix + heading, [expand(p) for p in body]))
        result[kind] = {"title": f"Shoot Shoot Hero — {ui[kind]}", "intro": doc["intro"], "sections": sections}
    return result


def validate_date(locale: str, label: str) -> None:
    effective = date.fromisoformat(EFFECTIVE_DATE)
    # Month names are written out except in Korean, Japanese and Vietnamese.
    month_names = {
        "de": "Dezember", "en": "December", "es-419": "diciembre", "fr": "décembre",
        "pt-BR": "dezembro", "pt-PT": "dezembro", "ru": "декабря", "th": "ธันวาคม",
    }
    expected = [effective.day, effective.year]
    if locale in month_names:
        if effective.month != 12 or month_names[locale] not in label:
            raise ValueError(f"{locale}: check the effective month")
    else:
        expected.append(effective.month)
    if sorted(map(int, re.findall(r"\d+", label))) != sorted(expected):
        raise ValueError(f"{locale}: inconsistent effective date: {label}")


def validate_paragraph(source: str, translation: str, context: str) -> None:
    def targets(value):
        return sorted(m[2] for m in LINK.finditer(value))

    if not translation.strip() or targets(source) != targets(translation):
        raise ValueError(f"{context}: missing text or changed link destination")
    if translation.count("**") != source.count("**") or "](" in LINK.sub("", translation):
        raise ValueError(f"{context}: check emphasis and links")
    if "@mail" in translation or "@address" in translation:
        raise ValueError(f"{context}: unresolved variable")
    # A repeated legal reference may be abbreviated in one language.
    def numbers(value):
        return set(re.findall(r"\d+", LINK.sub("", value)))

    missing = numbers(source) - numbers(translation)
    if missing:
        raise ValueError(f"{context}: missing numeric references {sorted(missing)}")


def render_sections(kind: str, doc: dict, ui: dict) -> str:
    esc = html.escape
    labels = ui["shortcuts"][:3] if kind == "terms" else ui["shortcuts"][3:]
    shortcuts = "".join(f'<a href="#{key}">{esc(text)}</a>'
                        for key, text in zip(ANCHORS[kind].values(), labels))
    contents, sections = [], []
    for index, (heading, paragraphs) in enumerate(doc["sections"], 1):
        anchor = ANCHORS[kind].get(index, f"section-{index}")
        contents.append(f'<li><a href="#{anchor}">{esc(heading)}</a></li>')
        body = []
        for value in paragraphs:
            linked = LINK.sub(lambda m: f'<a href="{m[2]}">{m[1]}</a>', esc(value))
            marked = re.sub(r"\*\*([^*]+)\*\*", r"<strong>\1</strong>", linked)
            body.append(f"<p>{marked}</p>")
        sections.append(f'<section id="{anchor}" class="legal-section"><h2>{esc(heading)}</h2>{"".join(body)}</section>')
    return (f'<nav class="shortcuts" aria-label="{esc(ui[kind])}">{shortcuts}</nav>'
            f'<details><summary>{esc(ui["contents"])}</summary><ol>{"".join(contents)}</ol></details>'
            + "\n".join(sections) + f'<a class="back-to-top" href="#main">{esc(ui["top"])}</a>')
