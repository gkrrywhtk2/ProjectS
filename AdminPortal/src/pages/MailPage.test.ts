import { describe, expect, it } from "vitest";
import { emptyDraft, requestFromDraft } from "./MailPage";

describe("optional admin mail input", () => {
  it("prepares a reward without a title, body or audit note", () => {
    const draft = { ...emptyDraft(), itemId: "gold" };
    const request = requestFromDraft(draft, new Set(["gold"]));
    expect(request.reason).toBe("");
    expect(request.title).toEqual({ ko: "보상 지급", en: "Reward", ja: "報酬" });
    expect(Object.values(request.body).every(Boolean)).toBe(true);
  });
  it("uses one message across all locales and accepts a short note", () => {
    const draft = { ...emptyDraft(), itemId: "gold", title: "복구", body: "보상", reason: "수정" };
    const request = requestFromDraft(draft, new Set(["gold"]));
    expect(request.title).toEqual({ ko: "복구", en: "복구", ja: "복구" });
    expect(request.body).toEqual({ ko: "보상", en: "보상", ja: "보상" });
    expect(request.reason).toBe("수정");
  });
});
