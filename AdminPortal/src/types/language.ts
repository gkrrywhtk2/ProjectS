import contract from "../../../Infrastructure/boss-season-domain/python/project_s_languages.json";
import defaults from "../../../Infrastructure/boss-season-domain/python/project_s_localized_defaults.json";

export const RELEASED_LANGUAGES: [string, string][] = contract.languages
  .filter((language) => language.state === "released")
  .map((language): [string, string] => [language.code, language.nativeName])
  .sort(([a], [b]) => a === "ko" ? -1 : b === "ko" ? 1 : a.localeCompare(b));

// Preserve the v1 normalized service request shape, including idempotency hashes.
export const LEGACY_SERVICE_CODES = ["ko", "en"];

export function formatLanguage(code: string | null | undefined): string {
  if (!code) return "—";
  const language = contract.languages.find((item) => item.code === code);
  return language ? `${language.nativeName} (${code})` : code;
}

export function mailText(common: string, key: "title" | "body"): Record<string, string> {
  const entry = defaults.entries.find((item) => item.key === `mail.default_${key}`);
  const values = Object.fromEntries((entry?.values ?? []).map((item) => [item.locale, item.text]));
  return Object.fromEntries(RELEASED_LANGUAGES.map(([code]) => {
    const visited = new Set<string>();
    let current: string | undefined = code;
    while (current && !values[current] && !visited.has(current)) {
      visited.add(current);
      current = contract.languages.find((item) => item.code === current)?.fallbackCode;
    }
    return [code, common || (current ? values[current] : "") || values[contract.defaultLanguageCode] || ""];
  }));
}
