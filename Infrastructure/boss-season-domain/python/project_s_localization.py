"""Language policy shared by the game API and admin API.

The JSON files are generated from Unity's catalog/String Tables and travel in the
domain layer. Legacy field names are retained only at the old wire/hash boundary.
"""
import json
from pathlib import Path

LEGACY_CODES = ("ko", "en", "ja")
LEGACY_SERVICE_CODES = ("ko", "en")


class LanguagePolicy:
    def __init__(self, contract, defaults=None):
        if contract.get("schemaVersion") != 1:
            raise ValueError("Unsupported language contract version.")
        self.languages = {row["code"]: row for row in contract["languages"]}
        self.codes = tuple(contract["releasedLanguageCodes"])
        self.default = contract["defaultLanguageCode"]
        if not self.codes or len(set(self.codes)) != len(self.codes) or self.default not in self.codes:
            raise ValueError("Invalid released language inventory.")
        for code in self.codes:
            if self.languages.get(code, {}).get("state") != "released":
                raise ValueError("Released language state does not match: " + code)
            self.fallbacks(code)  # Validate missing targets/cycles before serving a request.
        self.mail_codes = tuple(c for c in LEGACY_CODES if c in self.codes) + tuple(
            c for c in self.codes if c not in LEGACY_CODES)
        self.defaults = {
            entry["key"]: {value["locale"]: value["text"] for value in entry["values"]}
            for entry in (defaults or {}).get("entries", [])
        }

    def supports(self, code):
        return isinstance(code, str) and code in self.codes

    def fallbacks(self, code):
        result = []
        current = code
        while current in self.languages:
            if current in result:
                raise ValueError("Language fallback cycle: " + current)
            result.append(current)
            current = self.languages[current].get("fallbackCode")
            if current and current not in self.languages:
                raise ValueError("Missing language fallback: " + current)
        if self.default not in result:
            result.append(self.default)
        return result

    def resolve(self, values, code):
        if not isinstance(values, dict):
            return ""
        for candidate in self.fallbacks(code):
            text = values.get(candidate)
            if isinstance(text, str) and text.strip():
                return text
        return ""

    def default_text(self, key):
        values = self.defaults.get(key, {})
        return {code: self.resolve(values, code) for code in self.mail_codes}

    def wire(self, values):
        values = values if isinstance(values, dict) else {}
        # Existing JsonUtility clients still read these fields. New locales use entries.
        result = {code: values[code] for code in LEGACY_CODES if code in values}
        result["entries"] = [
            {"locale": code, "text": text}
            for code, text in sorted(values.items())
            if self.supports(code) and isinstance(text, str) and text.strip()
        ]
        return result


_ROOT = Path(__file__).parent
POLICY = LanguagePolicy(
    json.loads((_ROOT / "project_s_languages.json").read_text(encoding="utf-8")),
    json.loads((_ROOT / "project_s_localized_defaults.json").read_text(encoding="utf-8")),
)


def is_supported_language(code):
    return POLICY.supports(code)


def localized_wire(values):
    return POLICY.wire(values)
