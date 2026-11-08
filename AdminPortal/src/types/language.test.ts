import { afterEach, expect, it, vi } from "vitest";
import original from "../../../Infrastructure/boss-season-domain/python/project_s_languages.json";
import { LocalizedMailTextSchema } from "./api";

const contractPath = "../../../Infrastructure/boss-season-domain/python/project_s_languages.json";
afterEach(() => { vi.doUnmock(contractPath); vi.resetModules(); });

it("keeps unknown server language codes readable and accepts extensible message maps", async () => {
  const { formatLanguage } = await import("./language");
  expect(formatLanguage("ko")).toBe("한국어 (ko)");
  expect(formatLanguage("future-code")).toBe("future-code");
  expect(LocalizedMailTextSchema.parse({ fr: "Bonjour", en: "Hello" })).toEqual({ fr: "Bonjour", en: "Hello" });
  expect(LocalizedMailTextSchema.safeParse({ fr: 42 }).success).toBe(false);
});

it("derives eight language rows and common mail text from contract data", async () => {
  const contract = structuredClone(original);
  for (const code of ["fr", "de", "es", "pt-BR", "zh-Hant"]
    .filter((code) => !contract.releasedLanguageCodes.includes(code)).slice(0, 8 - contract.releasedLanguageCodes.length)) {
    contract.releasedLanguageCodes.push(code);
    contract.languages.push({ code, nativeName: code, localeCode: code, state: "released",
      fallbackCode: "en", aliases: [], rightToLeft: false });
  }
  vi.resetModules();
  vi.doMock(contractPath, () => ({ default: contract }));
  const { RELEASED_LANGUAGES, mailText } = await import("./language");
  expect(RELEASED_LANGUAGES).toHaveLength(8);
  const common = mailText("Shared notice", "body");
  for (const code of contract.releasedLanguageCodes) expect(common[code]).toBe("Shared notice");
  expect(mailText("", "title").fr).toBe("Reward");
});
