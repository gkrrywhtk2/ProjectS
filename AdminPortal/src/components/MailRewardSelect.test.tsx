import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { MailRewardSelect, mailRewardName } from "./MailRewardSelect";
import type { MailCatalogItem } from "../types/api";

const items: MailCatalogItem[] = [
  { itemId: "hero_enerzen_exp", itemType: "HeroExp", displayName: "펑키 조각", names: { ko: "펑키 조각", en: "Funky Fragment", ja: "ファンキーの欠片" }, maxQuantity: 1_000_000 },
  { itemId: "epic_key", itemType: "EpicKey", displayName: "고급 상자 열쇠", names: { ko: "고급 상자 열쇠", en: "Epic Key", ja: "高級の鍵" }, maxQuantity: 1_000_000 },
  { itemId: "rune_101106", itemType: "Rune", displayName: "치명타 확률 룬  VI", names: { ko: "치명타 확률 룬  VI", en: "Critical Chance Rune VI", ja: "会心率ルーン VI" }, maxQuantity: 10 },
];

describe("mail reward selection", () => {
  it("shows game names while submitting the stable item ID", () => {
    const changed = vi.fn();
    render(<MailRewardSelect items={items} value="" onChange={changed} />);
    expect(screen.getByRole("option", { name: "펑키 조각" })).toHaveValue("hero_enerzen_exp");
    expect(screen.getByRole("option", { name: "고급 상자 열쇠" })).toHaveValue("epic_key");
    expect(screen.getByRole("option", { name: "치명타 확률 룬 VI" })).toHaveValue("rune_101106");
    expect(screen.queryByText("HeroExp")).not.toBeInTheDocument();
    expect(screen.queryByText("hero_enerzen_exp")).not.toBeInTheDocument();
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "rune_101106" } });
    expect(changed).toHaveBeenCalledWith("rune_101106");
  });
  it("uses the same display names in previews and history", () => {
    expect(mailRewardName("hero_enerzen_exp", items)).toBe("펑키 조각");
    expect(mailRewardName("epic_key", items)).toBe("고급 상자 열쇠");
  });
});
