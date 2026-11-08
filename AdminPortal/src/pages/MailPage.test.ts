import { describe, expect, it } from "vitest";
import { emptyDraft, requestFromDraft } from "./MailPage";
import { RELEASED_LANGUAGES, mailText } from "../types/language";

describe("optional admin mail input", () => {
  it("prepares a reward without a title, body or audit note", () => {
    const draft = { ...emptyDraft(), itemId: "gold" };
    const request = requestFromDraft(draft, new Set(["gold"]));
    expect(request.reason).toBe("");
    expect(request.title).toEqual(mailText("", "title"));
    expect(request.title["pt-PT"]).toBe("Recompensa");
    expect(request.title["pt-BR"]).toBe("Recompensa");
    expect(Object.values(request.body).every(Boolean)).toBe(true);
  });
  it("uses one message across all locales and accepts a short note", () => {
    const draft = { ...emptyDraft(), itemId: "gold", title: "복구", body: "보상", reason: "수정" };
    const request = requestFromDraft(draft, new Set(["gold"]));
    expect(request.title).toEqual(Object.fromEntries(RELEASED_LANGUAGES.map(([code]) => [code, "복구"])));
    expect(request.body).toEqual(Object.fromEntries(RELEASED_LANGUAGES.map(([code]) => [code, "보상"])));
    expect(request.reason).toBe("수정");
  });
});
