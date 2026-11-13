import { describe, expect, it } from "vitest";
import { emptyDraft, mailMessageName, requestFromDraft } from "./MailPage";

describe("optional admin mail input", () => {
  it("prepares a reward without a title, body or audit note", () => {
    const draft = { ...emptyDraft(), itemId: "gold" };
    const request = requestFromDraft(draft, new Set(["gold"]));
    expect(request.reason).toBe("");
    expect(request.titleCode).toBe("MAIL_DEFAULT_TITLE");
    expect(request.bodyCode).toBe("MAIL_DEFAULT_BODY");
    expect(request).not.toHaveProperty("title");
    expect(request).not.toHaveProperty("body");
  });
  it("retains the audit note without putting it in the game message", () => {
    const draft = { ...emptyDraft(), itemId: "gold", reason: "수정" };
    const request = requestFromDraft(draft, new Set(["gold"]));
    expect(request.titleCode).toBe("MAIL_DEFAULT_TITLE");
    expect(request.reason).toBe("수정");
  });
  it("sends the selected client-owned appreciation message as codes only", () => {
    const draft = { ...emptyDraft(), itemId: "gold", message: "thanks" };
    const request = requestFromDraft(draft, new Set(["gold"]));
    expect(request.titleCode).toBe("MAIL_GIFT_THANKS");
    expect(request.bodyCode).toBe("MAIL_GIFT_THANKS");
    expect(request).not.toHaveProperty("title");
    expect(request).not.toHaveProperty("body");
  });
  it("shows the selected message in history and preserves historical titles", () => {
    expect(mailMessageName({ title: { ko: "보상 지급" }, titleCode: "MAIL_GIFT_THANKS", bodyCode: "MAIL_GIFT_THANKS" }))
      .toContain("감사의 마음을 담아 선물을 드립니다");
    expect(mailMessageName({ title: { ko: "기존 우편" } })).toBe("기존 우편");
  });
});
