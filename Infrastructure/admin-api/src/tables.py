"""Operator-editable game tables (hero/box level-up costs, rename cost, entry costs, energy, daily-dungeon rewards).

Each table is one DynamoDB row in the game's PlayerState table (``system#table#<id> / CURRENT``).
The game Lambda reads it with a short cache and falls back to its compiled defaults when the row is
missing, so nothing changes until an admin publishes. Every publish also writes an immutable
history row (used for rollback) and an audit event.

Stored shape: ``{"version": int, "values": {"<key>": int}}`` where keys are flat strings such as
``hero_upgrade.Normal.3``, ``box_upgrade.12`` or ``profile_rename_gem_cost``.
"""
import csv
import io
import time
import uuid

from authz import require_balance_write
from service_control import LEDGER_TTL_SECONDS, _aws_error_code, _ddb_map, _request_hash
from validation import ApiError, _integer, _uuid_field, json_compatible, optional_reason

HISTORY_PREFIX = "HISTORY#"
HISTORY_LIMIT = 20
MAX_CSV_BYTES = 64 * 1024
MAX_AUDIT_CHANGES = 100
BIG_JUMP_FACTOR = 5
MAX_GOLD = 100_000_000
LEVEL_HEADER = ["costId", "currency", "level", "amount"]
SETTINGS_HEADER = ["key", "value", "description"]


def table_pk(table_id):
    return f"system#table#{table_id}"


def current_key(table_id):
    return {"pk": table_pk(table_id), "sk": "CURRENT"}


def _read_rows(text):
    """Return (rows, error). Rows are (line_number, cells) with blanks and # comments removed."""
    if not isinstance(text, str) or not text.strip():
        return None, "CSV 내용이 비어 있습니다."
    if len(text.encode("utf-8")) > MAX_CSV_BYTES:
        return None, "CSV가 너무 큽니다 (최대 64KB)."
    rows = []
    for line_number, record in enumerate(csv.reader(io.StringIO(text.lstrip("﻿"), newline="")), start=1):
        cells = [cell.strip() for cell in record]
        if any(cells) and not cells[0].startswith("#"):
            rows.append((line_number, cells))
    if not rows:
        return None, "CSV에 데이터가 없습니다."
    return rows, None


def _header_error(rows, expected):
    line, header = rows[0]
    if len(header) < len(expected) or [c.lower() for c in header[:len(expected)]] != [e.lower() for e in expected]:
        return f"{line}행: 헤더는 {','.join(expected)} 이어야 합니다."
    return None


class LevelTable:
    """Rows of ``costId,currency,level,amount``: one cost id per group, one row per level."""
    kind = "levels"

    def __init__(self, table_id, title, description, groups, levels, currency="gold", max_amount=MAX_GOLD,
                 noun="비용", caption=None, group_labels=None, group_currencies=None, group_max=None, min_amount=1):
        self.table_id, self.title, self.description = table_id, title, description
        self.noun, self.caption, self.group_labels = noun, caption, group_labels or {}
        self.group_currencies, self.group_max = group_currencies or {}, group_max or {}
        self.groups = groups            # {cost_id: default(level) -> int}
        self.levels = tuple(levels)
        self.currency = currency
        self.max_amount = max_amount
        self.min_amount = min_amount

    def key(self, cost_id, level):
        return f"{cost_id}.{level}"

    def defaults(self):
        return {self.key(g, l): int(fn(l)) for g, fn in self.groups.items() for l in self.levels}

    def label(self, key):
        cost_id, level = key.rsplit(".", 1)
        name = self.group_labels.get(cost_id) or (cost_id.split('.')[-1] if len(self.groups) > 1 else self.title)
        return f"{name} Lv.{level}"

    def effective(self, row):
        values = self.defaults()
        stored = (row or {}).get("values")
        if isinstance(stored, dict):
            for key, amount in stored.items():
                if key in values and not isinstance(amount, bool):
                    try:
                        values[key] = int(amount)
                    except (TypeError, ValueError):
                        continue
        return values

    def parse_csv(self, text):
        rows, error = _read_rows(text)
        if error:
            return None, [error]
        error = _header_error(rows, LEVEL_HEADER)
        if error:
            return None, [error]
        errors, seen, values = [], {}, {}
        for line, cells in rows[1:]:
            if len(cells) < 4 or not all(cells[:4]):
                errors.append(f"{line}행: costId,currency,level,amount 4개 열이 모두 필요합니다.")
                continue
            cost_id, currency, level_text, amount_text = cells[:4]
            if cost_id not in self.groups:
                errors.append(f"{line}행: 알 수 없는 costId '{cost_id}' (허용: {', '.join(self.groups)})")
                continue
            expected_currency = self.group_currencies.get(cost_id, self.currency)
            if currency.lower() != expected_currency:
                errors.append(f"{line}행: {cost_id}의 currency는 {expected_currency}만 지원합니다 ('{currency}').")
                continue
            try:
                level, amount = int(level_text), int(amount_text)
            except ValueError:
                errors.append(f"{line}행: level과 amount는 정수여야 합니다.")
                continue
            if level not in self.levels:
                errors.append(f"{line}행: level은 {self.levels[0]}~{self.levels[-1]} 이어야 합니다 ({level}).")
                continue
            max_amount = self.group_max.get(cost_id, self.max_amount)
            if not self.min_amount <= amount <= max_amount:
                errors.append(f"{line}행: amount는 {self.min_amount}~{max_amount:,} 이어야 합니다 ({amount}).")
                continue
            key = self.key(cost_id, level)
            if key in seen:
                errors.append(f"{line}행: {cost_id} level {level}이(가) {seen[key]}행과 중복됩니다.")
                continue
            seen[key], values[key] = line, amount
        for cost_id in self.groups:
            missing = [l for l in self.levels if self.key(cost_id, l) not in values]
            if missing:
                errors.append(f"{cost_id}: level {', '.join(map(str, missing))} 행이 없습니다 (전체 레벨이 필요합니다).")
        return (None, errors) if errors else (values, [])

    def to_csv(self, values):
        out = io.StringIO()
        writer = csv.writer(out, lineterminator="\n")
        writer.writerow(LEVEL_HEADER)
        for cost_id in self.groups:
            for level in self.levels:
                writer.writerow([cost_id, self.group_currencies.get(cost_id, self.currency), level,
                                 values[self.key(cost_id, level)]])
        return out.getvalue()

    def view(self, values):
        view = {"kind": "levels", "currency": self.currency, "levels": list(self.levels), "noun": self.noun,
                "groups": [{"id": g, "label": self.group_labels.get(g), "currency": self.group_currencies.get(g, self.currency), "values": [values[self.key(g, l)] for l in self.levels]}
                           for g in self.groups]}
        if self.caption:
            view["caption"] = self.caption
        return view

    def warnings(self, before, after):
        found = []
        for cost_id in self.groups:
            for level in self.levels[:-1]:
                if after[self.key(cost_id, level + 1)] < after[self.key(cost_id, level)]:
                    found.append(f"{cost_id}: level {level + 1} {self.noun}이 level {level}보다 낮습니다.")
        for level in self.levels:
            clear, perfect = self.key(f"{self.table_id}.clear", level), self.key(f"{self.table_id}.perfect", level)
            if clear in after and perfect in after and after[perfect] < after[clear]:
                found.append(f"level {level}: 퍼펙트 클리어 보상이 일반 클리어 보상보다 낮습니다.")
        found += _big_jumps(self, before, after)
        return found


class SettingsTable:
    """Rows of ``key,value,description``; every key must be present."""
    kind = "settings"

    def __init__(self, table_id, title, description, settings):
        self.table_id, self.title, self.description = table_id, title, description
        self.settings = settings  # {key: {"default", "min", "max", "label", "unit"}}

    def defaults(self):
        return {key: spec["default"] for key, spec in self.settings.items()}

    def label(self, key):
        return self.settings[key]["label"]

    def effective(self, row):
        values = self.defaults()
        stored = (row or {}).get("values")
        if isinstance(stored, dict):
            for key, amount in stored.items():
                if key in values and not isinstance(amount, bool):
                    try:
                        values[key] = int(amount)
                    except (TypeError, ValueError):
                        continue
        return values

    def _describe(self, key):
        spec = self.settings[key]
        return f"{spec['label']} ({spec['unit']}, 기본 {spec['default']}, {spec['min']}~{spec['max']})"

    def parse_csv(self, text):
        rows, error = _read_rows(text)
        if error:
            return None, [error]
        error = _header_error(rows, SETTINGS_HEADER[:2])
        if error:
            return None, [error]
        errors, seen, values = [], {}, {}
        for line, cells in rows[1:]:
            if len(cells) < 2 or not cells[0] or not cells[1]:
                errors.append(f"{line}행: key,value 2개 열이 필요합니다.")
                continue
            key = cells[0]
            if key not in self.settings:
                errors.append(f"{line}행: 알 수 없는 key '{key}' (허용: {', '.join(self.settings)})")
                continue
            try:
                value = int(cells[1])
            except ValueError:
                errors.append(f"{line}행: value는 정수여야 합니다 ('{cells[1]}').")
                continue
            spec = self.settings[key]
            if not spec["min"] <= value <= spec["max"]:
                errors.append(f"{line}행: {key}는 {spec['min']}~{spec['max']} 이어야 합니다 ({value}).")
                continue
            if key in seen:
                errors.append(f"{line}행: {key}이(가) {seen[key]}행과 중복됩니다.")
                continue
            seen[key], values[key] = line, value
        missing = [key for key in self.settings if key not in values]
        if missing and not errors:
            errors.append(f"다음 key 행이 없습니다: {', '.join(missing)}")
        return (None, errors) if errors else (values, [])

    def to_csv(self, values):
        out = io.StringIO()
        writer = csv.writer(out, lineterminator="\n")
        writer.writerow(SETTINGS_HEADER)
        for key in self.settings:
            writer.writerow([key, values[key], self._describe(key)])
        return out.getvalue()

    def view(self, values):
        return {"kind": "settings", "items": [
            {"key": key, "label": spec["label"], "unit": spec["unit"], "value": values[key],
             "default": spec["default"], "min": spec["min"], "max": spec["max"]}
            for key, spec in self.settings.items()]}

    def warnings(self, before, after):
        return _big_jumps(self, before, after)


BOX_HEADER = ["stageId", "box", "itemId", "count"]
BOX_MAX_ITEMS = 8


class RewardBoxTable:
    """Stage-clear reward boxes: rows ``stageId,box,itemId,count``; one or more items per box.

    Stored flat as ``stage_box.<stage>-<level>-<box>.<position>.<itemId> -> count`` so the generic
    publish/history/diff machinery keeps working; the position keeps the display order of a box's items.
    The set of boxes (stage x level x box 1-3) comes from the exported content and is not editable here.
    """
    kind = "boxes"

    def __init__(self, table_id, title, description, defaults_by_box, allowed_items, caption=None):
        self.table_id, self.title, self.description, self.caption = table_id, title, description, caption
        self.default_boxes = defaults_by_box   # {"1-1-1": [("gold", 1000), ...]}
        self.allowed_items = allowed_items     # {itemId: max count}

    @staticmethod
    def key(box_id, position, item_id):
        return f"stage_box.{box_id}.{position}.{item_id}"

    def _flatten(self, boxes):
        return {self.key(box_id, position, item_id): int(count)
                for box_id, items in boxes.items() for position, (item_id, count) in enumerate(items)}

    def defaults(self):
        return self._flatten(self.default_boxes)

    def _boxes(self, values):
        """Rebuild {box_id: [(item, count)]} from flat values; invalid entries are ignored."""
        found = {}
        for key, amount in (values or {}).items():
            parts = key.split(".") if isinstance(key, str) else []
            if (len(parts) != 4 or parts[0] != "stage_box" or parts[1] not in self.default_boxes
                    or not parts[2].isdigit() or parts[3] not in self.allowed_items
                    or isinstance(amount, bool)):
                continue
            try:
                count = int(amount)
            except (TypeError, ValueError):
                continue
            if 1 <= count <= self.allowed_items[parts[3]]:
                found.setdefault(parts[1], []).append((int(parts[2]), parts[3], count))
        boxes = {}
        for box_id, default_items in self.default_boxes.items():
            entries = sorted(found.get(box_id, []))
            seen, items = set(), []
            for _position, item_id, count in entries:
                if item_id not in seen and len(items) < BOX_MAX_ITEMS:
                    seen.add(item_id)
                    items.append((item_id, count))
            boxes[box_id] = items or list(default_items)
        return boxes

    def effective(self, row):
        stored = (row or {}).get("values")
        if not isinstance(stored, dict) or not stored:
            return self.defaults()
        return self._flatten(self._boxes(stored))

    def label(self, key):
        _, box_id, _position, item_id = key.split(".")
        stage, level, box = box_id.split("-")
        return f"{stage}-{level} 상자{box} {item_id}"

    def parse_csv(self, text):
        rows, error = _read_rows(text)
        if error:
            return None, [error]
        error = _header_error(rows, BOX_HEADER)
        if error:
            return None, [error]
        errors, boxes, seen = [], {}, {}
        for line, cells in rows[1:]:
            if len(cells) < 4 or not all(cells[:4]):
                errors.append(f"{line}행: stageId,box,itemId,count 4개 열이 모두 필요합니다.")
                continue
            stage_id, box_text, item_id, count_text = cells[:4]
            try:
                box, count = int(box_text), int(count_text)
            except ValueError:
                errors.append(f"{line}행: box와 count는 정수여야 합니다.")
                continue
            box_id = f"{stage_id}-{box}"
            if box_id not in self.default_boxes:
                errors.append(f"{line}행: 존재하지 않는 상자입니다 ({stage_id} 상자 {box}).")
                continue
            if item_id not in self.allowed_items:
                errors.append(f"{line}행: 지급할 수 없는 itemId '{item_id}'.")
                continue
            if not 1 <= count <= self.allowed_items[item_id]:
                errors.append(f"{line}행: {item_id} count는 1~{self.allowed_items[item_id]:,} 이어야 합니다 ({count}).")
                continue
            if (box_id, item_id) in seen:
                errors.append(f"{line}행: {stage_id} 상자 {box}의 {item_id}이(가) {seen[(box_id, item_id)]}행과 중복됩니다.")
                continue
            if len(boxes.get(box_id, [])) >= BOX_MAX_ITEMS:
                errors.append(f"{line}행: 상자 하나에는 아이템을 최대 {BOX_MAX_ITEMS}개까지 넣을 수 있습니다.")
                continue
            seen[(box_id, item_id)] = line
            boxes.setdefault(box_id, []).append((item_id, count))
        missing = [box_id for box_id in self.default_boxes if box_id not in boxes]
        if missing and not errors:
            errors.append("보상이 없는 상자가 있습니다 (모든 상자에 1개 이상 필요): " + ", ".join(missing[:10]))
        return (None, errors) if errors else (self._flatten(boxes), [])

    def to_csv(self, values):
        out = io.StringIO()
        writer = csv.writer(out, lineterminator="\n")
        writer.writerow(BOX_HEADER)
        for box_id, items in self._boxes(values).items():
            stage, level, box = box_id.split("-")
            for item_id, count in items:
                writer.writerow([f"{stage}-{level}", box, item_id, count])
        return out.getvalue()

    def view(self, values):
        view = {"kind": "boxes", "boxes": [
            {"stageId": box_id.rsplit("-", 1)[0], "box": int(box_id.rsplit("-", 1)[1]),
             "items": [{"itemId": item_id, "count": count} for item_id, count in items]}
            for box_id, items in self._boxes(values).items()]}
        if self.caption:
            view["caption"] = self.caption
        return view

    def warnings(self, before, after):
        old, new = self._boxes(before), self._boxes(after)
        found = []
        for box_id, items in new.items():
            before_counts = dict(old[box_id])
            for item_id, count in items:
                previous = before_counts.get(item_id)
                if previous and (count > previous * BIG_JUMP_FACTOR or count * BIG_JUMP_FACTOR < previous):
                    found.append(f"{box_id} {item_id}: {previous:,} → {count:,} (5배 이상 변화)")
        return found


def _big_jumps(table, before, after):
    found = []
    for key, new in after.items():
        old = before[key]
        if old != new and old > 0 and (new > old * BIG_JUMP_FACTOR or new * BIG_JUMP_FACTOR < old):
            found.append(f"{table.label(key)}: {old:,} → {new:,} (5배 이상 변화)")
    return found


# Mirrors the compiled defaults in the game Lambda; test_tables_admin_game_contract keeps them in sync.
HERO_MAX_LEVEL = 10
HERO_DEFAULTS = {"Normal": (100, 20), "Rare": (150, 30), "Epic": (200, 40), "Legend": (300, 50)}
BOX_MAX_LEVEL = 30
BOX_BASE_COST, BOX_COST_STEP = 1000, 100
# Stage-clear reward boxes (main stage 1, levels 1-9, boxes 1-3); mirrors the game Lambda's
# STAGE_REWARD_BOX_CATALOG, which test_tables_admin_game_contract keeps in sync.
BOX_DEFAULTS = {f"{stage}-{level}-{box}": [("gold", 1000)]
                for stage in range(1, 6) for level in range(1, 10) for box in (1, 2, 3)}
BOX_DEFAULTS["1-1-3"] = [("gold", 1000), ("skill_0_piece", 50)]
_BOX_HERO_IDS = ("cozic", "dunk", "enerzen", "firero", "hook", "opti", "shuri", "soni")
# itemId -> max count per box. Only item types the stage-reward grant path supports.
BOX_ALLOWED_ITEMS = {
    "gold": MAX_GOLD, "gem": 1_000_000, "normal_key": 1_000_000, "epic_key": 1_000_000,
    "dungeon_key": 1_000_000, "energe": 1_000_000,
    **{f"skill_{i}_piece": 1_000_000 for i in (0, 1, 3, 4, 5, 6, 7, 8, 9, 10)},
    **{f"hero_{name}_exp": 1_000_000 for name in _BOX_HERO_IDS},
}
# Skill level-up: same cost for every skill, upgrading from level 1..9 (level + 1) * step.
SKILL_MAX_LEVEL = 10
SKILL_GOLD_STEP, SKILL_PIECE_STEP = 500, 50
MAX_SKILL_PIECES = 1_000_000
# Daily dungeons are stages 101 (gold) / 102 (gem), levels 1-9; defaults mirror the exported stage catalog.
DUNGEON_MAX_LEVEL = 9
DUNGEON_GOLD_BASE, DUNGEON_GOLD_STEP = 500, 100
DUNGEON_GEM_BASE, DUNGEON_GEM_STEP = 50, 10
MAX_DUNGEON_GEM = 1_000_000


def _dungeon_table(table_id, title, currency, base, step, max_amount, label):
    return LevelTable(
        table_id, title,
        f"일일던전({label}) 클리어 보상. 클리어는 일반 클리어, 퍼펙트는 체력 100%로 클리어했을 때입니다.",
        {f"{table_id}.clear": (lambda level, b=base, s=step: b + s * (level - 1)),
         f"{table_id}.perfect": (lambda level, b=base, s=step: b + s * (level - 1))},
        range(1, DUNGEON_MAX_LEVEL + 1), currency=currency, max_amount=max_amount, noun="보상",
        caption=f"값은 해당 던전 레벨을 클리어했을 때 받는 {label}입니다. 이미 진행 중인 판에도 정산 시점 값이 적용됩니다.",
        group_labels={f"{table_id}.clear": "클리어", f"{table_id}.perfect": "퍼펙트 클리어"})

TABLES = {table.table_id: table for table in (
    LevelTable(
        "hero_upgrade", "히어로 레벨업 비용",
        "히어로 레벨업 시 드는 골드. 등급(Normal/Rare/Epic/Legend)과 현재 레벨 → 다음 레벨 기준.",
        {f"hero_upgrade.{rank}": (lambda level, b=base, s=step: b + s * (level - 1))
         for rank, (base, step) in HERO_DEFAULTS.items()},
        range(1, HERO_MAX_LEVEL)),
    LevelTable(
        "box_upgrade", "박스 레벨업 비용",
        "박스 강화 시 드는 골드. 현재 레벨 → 다음 레벨 기준 (최대 레벨은 강화 불가).",
        {"box_upgrade": lambda level: BOX_BASE_COST + BOX_COST_STEP * (level - 1)},
        range(1, BOX_MAX_LEVEL)),
    LevelTable(
        "skill_upgrade", "스킬 레벨업 비용",
        "스킬 레벨업에 드는 골드와 스킬 조각. 모든 스킬에 같은 값이 적용되며 현재 레벨 → 다음 레벨 기준입니다.",
        {"skill_upgrade.gold": (lambda level: SKILL_GOLD_STEP * (level + 1)),
         "skill_upgrade.exp": (lambda level: SKILL_PIECE_STEP * (level + 1))},
        range(1, SKILL_MAX_LEVEL), currency="gold", noun="비용",
        caption="값은 “해당 레벨에서 다음 레벨로 올릴 때” 드는 골드와 스킬 조각입니다. 모든 스킬에 같은 값이 적용됩니다.",
        group_labels={"skill_upgrade.gold": "골드", "skill_upgrade.exp": "스킬 조각"},
        group_currencies={"skill_upgrade.gold": "gold", "skill_upgrade.exp": "piece"},
        group_max={"skill_upgrade.exp": MAX_SKILL_PIECES}),
    LevelTable(
        "rune_fusion", "룬 합성 비용",
        "룬 합성에 드는 골드. 모든 룬에 같은 값이 적용되며 현재 레벨 → 다음 레벨 기준입니다.",
        {"rune_fusion": lambda level: 0}, range(1, 6), min_amount=0,
        caption="값은 각 룬을 해당 레벨에서 다음 레벨로 합성할 때 드는 골드입니다. 6레벨은 합성할 수 없습니다."),
    _dungeon_table("gold_dungeon", "골드 던전 보상", "gold", DUNGEON_GOLD_BASE, DUNGEON_GOLD_STEP, MAX_GOLD, "골드"),
    _dungeon_table("gem_dungeon", "젬 던전 보상", "gem", DUNGEON_GEM_BASE, DUNGEON_GEM_STEP, MAX_DUNGEON_GEM, "젬"),
    RewardBoxTable(
        "stage_box", "스테이지 클리어 상자 보상",
        "스테이지 클리어 시 열리는 상자 3개의 보상. 상자1은 클리어, 상자2는 체력 50% 이상, 상자3은 체력 100% 클리어일 때 열립니다 (조건은 이 표에서 바꾸지 않습니다).",
        BOX_DEFAULTS, BOX_ALLOWED_ITEMS,
        caption="한 상자에 여러 아이템을 넣으려면 같은 stageId/box로 행을 여러 개 만드세요. 행 순서가 화면 표시 순서입니다."),
    SettingsTable(
        "costs", "재화 소모값",
        "이름 변경과 콘텐츠 입장에 필요한 재화. 입장 비용은 현재 클라이언트의 입장 가능 여부 확인에 쓰입니다.",
        {
            "profile_rename_gem_cost": {"default": 300, "min": 0, "max": 100_000, "label": "프로필 이름 변경 젬", "unit": "gem"},
            "stage_entry_energy_cost": {"default": 5, "min": 0, "max": 100, "label": "스테이지 입장 에너지", "unit": "energy"},
            "daily_dungeon_key_cost": {"default": 1, "min": 0, "max": 100, "label": "일일던전 입장 키", "unit": "key"},
        }),
    SettingsTable(
        "energy", "에너지 설정",
        "에너지 최대치와 1회 회복 시간. 변경하면 모든 유저의 에너지 계산에 적용됩니다.",
        {
            "energy_max": {"default": 30, "min": 1, "max": 1000, "label": "에너지 최대치", "unit": "energy"},
            "energy_recovery_seconds": {"default": 300, "min": 1, "max": 86_400, "label": "에너지 1회 회복 시간", "unit": "초"},
        }),
)}


def get_table(table_id):
    table = TABLES.get(table_id)
    if table is None:
        raise ApiError(404, "TABLE_NOT_FOUND")
    return table


def diff_values(table, before, after):
    # Keys can appear or disappear (reward boxes add/remove items); a missing side counts as 0.
    keys = list(dict.fromkeys([*before, *after]))
    return [{"key": key, "label": table.label(key), "before": before.get(key, 0), "after": after.get(key, 0)}
            for key in keys if before.get(key) != after.get(key)]


class TableService:
    def __init__(self, player_table, audit_table, dynamodb_client, clock=None):
        self.player_table = player_table
        self.audit_table = audit_table
        self.dynamodb = dynamodb_client
        self.clock = clock or time.time

    # ---- reads -------------------------------------------------------------------------
    def list_tables(self):
        items = []
        for table in TABLES.values():
            row = self._row(table.table_id)
            items.append({
                "tableId": table.table_id, "title": table.title, "description": table.description,
                "kind": table.kind, "version": int((row or {}).get("version", 0)),
                "hasPublished": row is not None, "updatedAt": (row or {}).get("updatedAt"),
                "updatedBy": (row or {}).get("updatedBy"),
            })
        return json_compatible({"tables": items})

    def get(self, table_id):
        table = get_table(table_id)
        row = self._row(table_id)
        values = table.effective(row)
        history = self.player_table.query(
            KeyConditionExpression="pk = :pk AND begins_with(sk, :prefix)",
            ExpressionAttributeValues={":pk": table_pk(table_id), ":prefix": HISTORY_PREFIX},
            ScanIndexForward=False, Limit=HISTORY_LIMIT,
        ).get("Items", [])
        return json_compatible({
            "tableId": table_id, "title": table.title, "description": table.description, "kind": table.kind,
            "version": int((row or {}).get("version", 0)), "hasPublished": row is not None,
            "updatedAt": (row or {}).get("updatedAt"), "updatedBy": (row or {}).get("updatedBy"),
            "csv": table.to_csv(values), "view": table.view(values),
            "history": [
                {key: item.get(key) for key in ("version", "updatedAt", "updatedBy", "reason", "eventType")}
                for item in history
            ],
        })

    def preview(self, table_id, payload):
        table = get_table(table_id)
        values, errors = table.parse_csv(self._csv_field(payload))
        result = {"valid": not errors, "errors": errors, "warnings": [], "diff": [], "changeCount": 0}
        if errors:
            return result
        before = table.effective(self._row(table_id))
        changes = diff_values(table, before, values)
        result.update({"warnings": table.warnings(before, values), "diff": changes, "changeCount": len(changes)})
        return result

    # ---- writes ------------------------------------------------------------------------
    def publish(self, table_id, payload, actor):
        require_balance_write(actor)
        table = get_table(table_id)
        mutation = {
            "requestId": _uuid_field(payload, "requestId"),
            "expectedVersion": _integer(payload.get("expectedVersion"), "expectedVersion", minimum=0),
            "csv": self._csv_field(payload),
            "reason": optional_reason(payload.get("reason")),
        }
        values, errors = table.parse_csv(mutation["csv"])
        if errors:
            raise ApiError(422, "TABLE_INVALID", " / ".join(errors[:5]))
        return self._commit(table, "TABLE_PUBLISHED", mutation, values, actor,
                            {"op": "publish", "tableId": table_id, **mutation})

    def rollback(self, table_id, payload, actor):
        require_balance_write(actor)
        table = get_table(table_id)
        mutation = {
            "requestId": _uuid_field(payload, "requestId"),
            "expectedVersion": _integer(payload.get("expectedVersion"), "expectedVersion", minimum=0),
            "targetVersion": _integer(payload.get("targetVersion"), "targetVersion", minimum=1),
            "reason": optional_reason(payload.get("reason")),
        }
        target = self.player_table.get_item(
            Key={"pk": table_pk(table_id), "sk": f"{HISTORY_PREFIX}{mutation['targetVersion']:010d}"},
            ConsistentRead=True).get("Item")
        if target is None:
            raise ApiError(404, "TABLE_VERSION_NOT_FOUND")
        values = table.effective({"values": target.get("values")})
        return self._commit(table, "TABLE_ROLLED_BACK", mutation, values, actor,
                            {"op": "rollback", "tableId": table_id, **mutation})

    # ---- copy another environment's published values (dev -> live) ---------------------
    def copy_preview(self, source, table_id):
        table, source_values, source_row = self._source_state(source, table_id)
        before = table.effective(self._row(table_id))
        changes = diff_values(table, before, source_values)
        return {
            "valid": True, "errors": [], "warnings": table.warnings(before, source_values),
            "diff": changes, "changeCount": len(changes),
            "sourceVersion": int((source_row or {}).get("version", 0)),
            "sourceHasPublished": source_row is not None,
        }

    def copy_from(self, source, table_id, payload, actor):
        require_balance_write(actor)
        mutation = {
            "requestId": _uuid_field(payload, "requestId"),
            "expectedVersion": _integer(payload.get("expectedVersion"), "expectedVersion", minimum=0),
            "sourceVersion": _integer(payload.get("sourceVersion"), "sourceVersion", minimum=0),
            "reason": optional_reason(payload.get("reason")),
        }
        table, values, source_row = self._source_state(source, table_id)
        source_version = int((source_row or {}).get("version", 0))
        if source_version != mutation["sourceVersion"]:
            # The source changed after the admin reviewed the preview.
            raise ApiError(409, "TABLE_SOURCE_CHANGED")
        return self._commit(table, "TABLE_COPIED_FROM_DEV", mutation, values, actor,
                            {"op": "copy", "tableId": table_id, **mutation},
                            extra={"sourceEnvironment": "dev", "sourceVersion": source_version})

    @staticmethod
    def _source_state(source, table_id):
        table = get_table(table_id)
        row = source._row(table_id)
        return table, table.effective(row), row

    def _commit(self, table, event_type, mutation, values, actor, hash_source, extra=None):
        table_id = table.table_id
        now = int(self.clock())
        request_hash = _request_hash(hash_source)
        ledger_key = {"pk": f"OPERATION#{actor['sub']}#{mutation['requestId']}", "sk": "RESULT"}
        replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
        if replay is not None:
            return self._replay(table_id, replay, request_hash)

        row = self._row(table_id)
        before_version = int((row or {}).get("version", 0))
        if before_version != mutation["expectedVersion"]:
            raise ApiError(409, "TABLE_VERSION_CONFLICT")
        changes = diff_values(table, table.effective(row), values)
        if not changes and row is not None:
            raise ApiError(422, "TABLE_NO_CHANGES")

        version = before_version + 1
        new_row = {**current_key(table_id), "version": version, "values": values, "updatedAt": now,
                   "updatedBy": actor["username"], "updatedBySub": actor["sub"], "reason": mutation["reason"]}
        history_row = {"pk": table_pk(table_id), "sk": f"{HISTORY_PREFIX}{version:010d}", "version": version,
                       "values": values, "updatedAt": now, "updatedBy": actor["username"],
                       "reason": mutation["reason"], "eventType": event_type, **(extra or {})}
        event_id = str(uuid.uuid4())
        event = {
            "pk": "GLOBAL", "sk": f"{now:020d}#{event_id}",
            "gsiActorPk": f"ACTOR#{actor['sub']}", "gsiActorSk": f"{now:020d}#{event_id}",
            "eventId": event_id, "eventType": event_type, "actorSub": actor["sub"],
            "actorUsername": actor["username"], "requestId": mutation["requestId"],
            "target": {"type": "TABLE", "id": table_id}, "reason": mutation["reason"],
            "before": {"version": before_version},
            "after": {"version": version, "changeCount": len(changes), "changes": changes[:MAX_AUDIT_CHANGES],
                      **(extra or {})},
            "createdAt": now,
        }
        saved_response = {"version": version, "changeCount": len(changes), "replayed": False}
        ledger = {**ledger_key, "requestHash": request_hash, "response": saved_response,
                  "createdAt": now, "expiresAt": now + LEDGER_TTL_SECONDS}
        put_current = {"TableName": self.player_table.name, "Item": _ddb_map(new_row)}
        if row is None:
            put_current["ConditionExpression"] = "attribute_not_exists(pk)"
        else:
            put_current["ConditionExpression"] = "attribute_exists(pk) AND #version = :expectedVersion"
            put_current["ExpressionAttributeNames"] = {"#version": "version"}
            put_current["ExpressionAttributeValues"] = _ddb_map({":expectedVersion": before_version})
        try:
            self.dynamodb.transact_write_items(TransactItems=[
                {"Put": put_current},
                {"Put": {"TableName": self.player_table.name, "Item": _ddb_map(history_row),
                         "ConditionExpression": "attribute_not_exists(pk)"}},
                {"Put": {"TableName": self.audit_table.name, "Item": _ddb_map(event),
                         "ConditionExpression": "attribute_not_exists(pk)"}},
                {"Put": {"TableName": self.audit_table.name, "Item": _ddb_map(ledger),
                         "ConditionExpression": "attribute_not_exists(pk)"}},
            ])
        except Exception as error:
            if _aws_error_code(error) != "TransactionCanceledException":
                raise
            replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
            if replay is not None:
                return self._replay(table_id, replay, request_hash)
            latest = self._row(table_id)
            if int((latest or {}).get("version", 0)) != mutation["expectedVersion"]:
                raise ApiError(409, "TABLE_VERSION_CONFLICT")
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")
        return {**saved_response, "table": self.get(table_id)}

    def _replay(self, table_id, ledger, request_hash):
        if ledger.get("requestHash") != request_hash:
            raise ApiError(409, "REQUEST_ID_REUSE_MISMATCH")
        response = json_compatible(ledger.get("response"))
        if not isinstance(response, dict) or "version" not in response:
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")
        return {**response, "replayed": True, "table": self.get(table_id)}

    def _row(self, table_id):
        return self.player_table.get_item(Key=current_key(table_id), ConsistentRead=True).get("Item")

    @staticmethod
    def _csv_field(payload):
        text = payload.get("csv")
        if not isinstance(text, str) or not text.strip():
            raise ApiError(422, "INVALID_REQUEST", "csv must be non-empty text.")
        return text
