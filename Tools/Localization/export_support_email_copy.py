#!/usr/bin/env python3
"""Export the support-email translation matrix from Excel to a Unity Resources JSON asset."""

from __future__ import annotations

import json
import re
import sys
import zipfile
from pathlib import Path
from xml.etree import ElementTree as ET


ROOT = Path(__file__).resolve().parents[2]
WORKBOOK = ROOT / "outputs/01a1dd98-d3a2-7a73-95b4-7d8df67ba05e/CustomerSupportEmailTranslations.xlsx"
OUTPUT = ROOT / "Assets/Resources/Localization/SupportEmailCopy.json"
LOCALES = ["de", "en", "es-419", "fr", "ja", "ko", "pt-BR", "pt-PT", "ru", "th", "vi"]
REQUIRED_KEYS = [
    "support.email.subject",
    "support.email.uid_label",
    "support.email.issue_label",
    "support.email.uid_unavailable",
]

MAIN_NS = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL_NS = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PKG_REL_NS = "http://schemas.openxmlformats.org/package/2006/relationships"
NS = {"m": MAIN_NS}


def load_sheet_path(book: zipfile.ZipFile) -> str:
    workbook = ET.fromstring(book.read("xl/workbook.xml"))
    first_sheet = workbook.find("m:sheets/m:sheet", NS)
    if first_sheet is None:
        raise ValueError("The workbook has no worksheets.")
    relationship_id = first_sheet.attrib.get(f"{{{REL_NS}}}id")
    relationships = ET.fromstring(book.read("xl/_rels/workbook.xml.rels"))
    relation = next(
        (item for item in relationships.findall(f"{{{PKG_REL_NS}}}Relationship")
         if item.attrib.get("Id") == relationship_id),
        None,
    )
    if relation is None:
        raise ValueError("The first worksheet relationship is missing.")
    target = relation.attrib["Target"].lstrip("/")
    return target if target.startswith("xl/") else f"xl/{target}"


def column_index(cell_reference: str) -> int:
    letters = re.match(r"[A-Z]+", cell_reference)
    if not letters:
        raise ValueError(f"Invalid cell reference: {cell_reference}")
    result = 0
    for char in letters.group(0):
        result = result * 26 + ord(char) - ord("A") + 1
    return result - 1


def read_cell(cell: ET.Element, shared_strings: list[str]) -> str:
    cell_type = cell.attrib.get("t")
    if cell_type == "inlineStr":
        return "".join(node.text or "" for node in cell.findall(".//m:t", NS))
    value = cell.find("m:v", NS)
    if value is None or value.text is None:
        return ""
    if cell_type == "s":
        return shared_strings[int(value.text)]
    return value.text


def read_rows(path: Path) -> list[dict[int, str]]:
    with zipfile.ZipFile(path) as book:
        shared_strings = []
        if "xl/sharedStrings.xml" in book.namelist():
            shared = ET.fromstring(book.read("xl/sharedStrings.xml"))
            shared_strings = [
                "".join(node.text or "" for node in item.findall(".//m:t", NS))
                for item in shared.findall("m:si", NS)
            ]
        worksheet = ET.fromstring(book.read(load_sheet_path(book)))
        rows: list[dict[int, str]] = []
        for row in worksheet.findall("m:sheetData/m:row", NS):
            values = {}
            for cell in row.findall("m:c", NS):
                reference = cell.attrib.get("r", "")
                values[column_index(reference)] = read_cell(cell, shared_strings)
            rows.append(values)
        return rows


def create_snapshot(workbook_path: Path) -> dict:
    rows = read_rows(workbook_path)
    header_position = next((index for index, row in enumerate(rows) if "Key" in row.values()), None)
    if header_position is None:
        raise ValueError("Could not find the Key header in the first worksheet.")
    header_row = rows[header_position]
    columns = {value: index for index, value in header_row.items() if value}
    missing_columns = [name for name in ["Key", *LOCALES] if name not in columns]
    if missing_columns:
        raise ValueError("Missing workbook columns: " + ", ".join(missing_columns))

    entries = []
    seen = set()
    key_column = columns["Key"]
    for row in rows[header_position + 1:]:
        key = row.get(key_column, "").strip()
        if not key:
            continue
        if key in seen:
            raise ValueError(f"Duplicate localization key: {key}")
        seen.add(key)
        values = []
        for locale in LOCALES:
            text = row.get(columns[locale], "").strip()
            if not text:
                raise ValueError(f"Missing translation: {key} ({locale})")
            values.append({"locale": locale, "text": text})
        entries.append({"key": key, "values": values})

    missing_keys = [key for key in REQUIRED_KEYS if key not in seen]
    if missing_keys:
        raise ValueError("Missing localization keys: " + ", ".join(missing_keys))
    unexpected_keys = sorted(seen - set(REQUIRED_KEYS))
    if unexpected_keys:
        raise ValueError("Unexpected localization keys: " + ", ".join(unexpected_keys))
    return {"schemaVersion": 1, "entries": entries}


def main() -> int:
    if not WORKBOOK.is_file():
        print(f"Translation workbook not found: {WORKBOOK}", file=sys.stderr)
        return 1
    snapshot = create_snapshot(WORKBOOK)
    output_text = json.dumps(snapshot, ensure_ascii=False, indent=2) + "\n"
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(output_text, encoding="utf-8")
    print(f"Exported {len(snapshot['entries'])} keys for {len(LOCALES)} locales to {OUTPUT}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
