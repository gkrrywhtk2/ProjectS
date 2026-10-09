export function formatLanguage(code: "en" | "ko" | "ja" | null | undefined): string {
  switch (code) {
    case "en": return "English (en)";
    case "ko": return "한국어 (ko)";
    case "ja": return "日本語 (ja)";
    default: return "—";
  }
}
