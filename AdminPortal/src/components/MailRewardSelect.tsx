import type { MailCatalogItem } from "../types/api";

const GROUPS = [
  ["Gold", "재화"], ["Gem", "재화"], ["Energe", "재화"],
  ["DungeonKey", "열쇠"], ["NormalKey", "열쇠"], ["EpicKey", "열쇠"],
  ["HeroExp", "영웅 조각"], ["SkillPiece", "스킬 조각"], ["Rune", "룬"], ["PlayerExp", "경험치"],
] as const;

export function mailRewardName(itemId: string, items: MailCatalogItem[]): string {
  return items.find((item) => item.itemId === itemId)?.displayName ?? itemId;
}

export function MailRewardSelect({ items, value, onChange }: {
  items: MailCatalogItem[]; value: string; onChange: (itemId: string) => void;
}) {
  const groups = new Map<string, MailCatalogItem[]>();
  for (const [kind, group] of GROUPS) {
    const matches = items.filter((item) => item.itemType === kind);
    if (matches.length) groups.set(group, [...(groups.get(group) ?? []), ...matches]);
  }
  const unknown = items.filter((item) => !GROUPS.some(([kind]) => kind === item.itemType));
  if (unknown.length) groups.set("기타", unknown);
  return <select id="mail-item" value={value} onChange={(event) => onChange(event.target.value)} required>
    <option value="">보상 아이템 선택</option>
    {[...groups].map(([group, rewards]) => <optgroup key={group} label={group}>
      {rewards.map((item) => <option key={item.itemId} value={item.itemId}>{item.displayName}</option>)}
    </optgroup>)}
  </select>;
}
