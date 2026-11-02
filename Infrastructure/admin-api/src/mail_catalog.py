"""Server supported mailbox rewards. The portal reads this catalog at runtime."""

MAIL_ITEMS = {
    "dungeon_key": ("DungeonKey", None),
    "energe": ("Energe", None),
    "epic_key": ("EpicKey", None),
    "gem": ("Gem", None),
    "gold": ("Gold", None),
    "hero_cozic_exp": ("HeroExp", "hero_cozic"),
    "hero_dunk_exp": ("HeroExp", "hero_dunk"),
    "hero_enerzen_exp": ("HeroExp", "hero_enerzen"),
    "hero_firero_exp": ("HeroExp", "hero_firero"),
    "hero_hook_exp": ("HeroExp", "hero_hook"),
    "hero_opti_exp": ("HeroExp", "hero_opti"),
    "hero_shuri_exp": ("HeroExp", "hero_shuri"),
    "hero_soni_exp": ("HeroExp", "hero_soni"),
    "normal_key": ("NormalKey", None),
    "player_exp": ("PlayerExp", None),
    "rune_100101": ("Rune", "100101"),
    "rune_100102": ("Rune", "100102"),
    "rune_100103": ("Rune", "100103"),
    "rune_100104": ("Rune", "100104"),
    "rune_100105": ("Rune", "100105"),
    "rune_100106": ("Rune", "100106"),
    "rune_101101": ("Rune", "101101"),
    "rune_101102": ("Rune", "101102"),
    "rune_101103": ("Rune", "101103"),
    "rune_101104": ("Rune", "101104"),
    "rune_101105": ("Rune", "101105"),
    "rune_101106": ("Rune", "101106"),
    "rune_102101": ("Rune", "102101"),
    "rune_102102": ("Rune", "102102"),
    "rune_102103": ("Rune", "102103"),
    "rune_102104": ("Rune", "102104"),
    "rune_102105": ("Rune", "102105"),
    "rune_102106": ("Rune", "102106"),
    "rune_103101": ("Rune", "103101"),
    "rune_103102": ("Rune", "103102"),
    "rune_103103": ("Rune", "103103"),
    "rune_103104": ("Rune", "103104"),
    "rune_103105": ("Rune", "103105"),
    "rune_103106": ("Rune", "103106"),
    "skill_0_piece": ("SkillPiece", 0),
    "skill_10_piece": ("SkillPiece", 10),
    "skill_1_piece": ("SkillPiece", 1),
    "skill_3_piece": ("SkillPiece", 3),
    "skill_4_piece": ("SkillPiece", 4),
    "skill_5_piece": ("SkillPiece", 5),
    "skill_6_piece": ("SkillPiece", 6),
    "skill_7_piece": ("SkillPiece", 7),
    "skill_8_piece": ("SkillPiece", 8),
    "skill_9_piece": ("SkillPiece", 9),
}


# Generated from the real RewardItemData.ItemName for ko/en/ja.
MAIL_ITEM_NAMES = {
    "dungeon_key": {
        "en": "Daily Dungeon Key",
        "ja": "デイリーダンジョンキー",
        "ko": "일일 던전 열쇠"
    },
    "energe": {
        "en": "Energy",
        "ja": "エネルギー",
        "ko": "에너지"
    },
    "epic_key": {
        "en": "Epic Chest Key",
        "ja": "エピック宝箱の鍵",
        "ko": "고급 상자 열쇠"
    },
    "gem": {
        "en": "Gem",
        "ja": "ジェム",
        "ko": "젬"
    },
    "gold": {
        "en": "Gold",
        "ja": "ゴールド",
        "ko": "골드"
    },
    "hero_cozic_exp": {
        "en": "Moki Fragment",
        "ja": "モキの欠片",
        "ko": "모키 조각"
    },
    "hero_dunk_exp": {
        "en": "Dunk Fragment",
        "ja": "ダンクの欠片",
        "ko": "덩크 조각"
    },
    "hero_enerzen_exp": {
        "en": "Funky Fragment",
        "ja": "ファンキーの欠片",
        "ko": "펑키 조각"
    },
    "hero_firero_exp": {
        "en": "Igni Fragment",
        "ja": "イグニの欠片",
        "ko": "이그니 조각"
    },
    "hero_hook_exp": {
        "en": "Cannon Fragment",
        "ja": "キャノンの欠片",
        "ko": "캐논 조각"
    },
    "hero_opti_exp": {
        "en": "Teco Fragment",
        "ja": "テコの欠片",
        "ko": "테코 조각"
    },
    "hero_shuri_exp": {
        "en": "Suri Fragment",
        "ja": "スーリの欠片",
        "ko": "수리 조각"
    },
    "hero_soni_exp": {
        "en": "Pico Fragment",
        "ja": "ピコの欠片",
        "ko": "피코 조각"
    },
    "normal_key": {
        "en": "Normal Chest Key",
        "ja": "ノーマル宝箱の鍵",
        "ko": "일반 상자 열쇠"
    },
    "player_exp": {
        "en": "Player EXP",
        "ja": "プレイヤー経験値",
        "ko": "플레이어 경험치"
    },
    "rune_100101": {
        "en": "Rune of Attack  I",
        "ja": "攻撃のルーン  I",
        "ko": "공격의 룬  I"
    },
    "rune_100102": {
        "en": "Rune of Attack  II",
        "ja": "攻撃のルーン  II",
        "ko": "공격의 룬  II"
    },
    "rune_100103": {
        "en": "Rune of Attack  III",
        "ja": "攻撃のルーン  III",
        "ko": "공격의 룬  III"
    },
    "rune_100104": {
        "en": "Rune of Attack  IV",
        "ja": "攻撃のルーン  IV",
        "ko": "공격의 룬  IV"
    },
    "rune_100105": {
        "en": "Rune of Attack  V",
        "ja": "攻撃のルーン  V",
        "ko": "공격의 룬  V"
    },
    "rune_100106": {
        "en": "Rune of Attack  VI",
        "ja": "攻撃のルーン  VI",
        "ko": "공격의 룬  VI"
    },
    "rune_101101": {
        "en": "Rune of Precision  I",
        "ja": "鋭さのルーン  I",
        "ko": "예리함의 룬  I"
    },
    "rune_101102": {
        "en": "Rune of Precision  II",
        "ja": "鋭さのルーン  II",
        "ko": "예리함의 룬  II"
    },
    "rune_101103": {
        "en": "Rune of Precision  III",
        "ja": "鋭さのルーン  III",
        "ko": "예리함의 룬  III"
    },
    "rune_101104": {
        "en": "Rune of Precision  IV",
        "ja": "鋭さのルーン  IV",
        "ko": "예리함의 룬  IV"
    },
    "rune_101105": {
        "en": "Rune of Precision  V",
        "ja": "鋭さのルーン  V",
        "ko": "예리함의 룬  V"
    },
    "rune_101106": {
        "en": "Rune of Precision  VI",
        "ja": "鋭さのルーン  VI",
        "ko": "예리함의 룬  VI"
    },
    "rune_102101": {
        "en": "Rune of Gale  I",
        "ja": "疾風のルーン  I",
        "ko": "질풍의 룬  I"
    },
    "rune_102102": {
        "en": "Rune of Gale  II",
        "ja": "疾風のルーン  II",
        "ko": "질풍의 룬  II"
    },
    "rune_102103": {
        "en": "Rune of Gale  III",
        "ja": "疾風のルーン  III",
        "ko": "질풍의 룬  III"
    },
    "rune_102104": {
        "en": "Rune of Gale  IV",
        "ja": "疾風のルーン  IV",
        "ko": "질풍의 룬  IV"
    },
    "rune_102105": {
        "en": "Rune of Gale  V",
        "ja": "疾風のルーン  V",
        "ko": "질풍의 룬  V"
    },
    "rune_102106": {
        "en": "Rune of Gale  VI",
        "ja": "疾風のルーン  VI",
        "ko": "질풍의 룬  VI"
    },
    "rune_103101": {
        "en": "Rune of Impact  I",
        "ja": "一撃のルーン  I",
        "ko": "일격의 룬  I"
    },
    "rune_103102": {
        "en": "Rune of Impact  II",
        "ja": "一撃のルーン  II",
        "ko": "일격의 룬  II"
    },
    "rune_103103": {
        "en": "Rune of Impact  III",
        "ja": "一撃のルーン  III",
        "ko": "일격의 룬  III"
    },
    "rune_103104": {
        "en": "Rune of Impact  IV",
        "ja": "一撃のルーン  IV",
        "ko": "일격의 룬  IV"
    },
    "rune_103105": {
        "en": "Rune of Impact  V",
        "ja": "一撃のルーン  V",
        "ko": "일격의 룬  V"
    },
    "rune_103106": {
        "en": "Rune of Impact  VI",
        "ja": "一撃のルーン  VI",
        "ko": "일격의 룬  VI"
    },
    "skill_0_piece": {
        "en": "Shuriken Piece",
        "ja": "手裏剣の欠片",
        "ko": "수리검 조각"
    },
    "skill_10_piece": {
        "en": "Enhancement Circle Piece",
        "ja": "強化魔法陣の欠片",
        "ko": "강화 마법진 조각"
    },
    "skill_1_piece": {
        "en": "Disco Ball Piece",
        "ja": "ディスコボールの欠片",
        "ko": "디스코볼 조각"
    },
    "skill_3_piece": {
        "en": "Fire Ball Piece",
        "ja": "ファイアボールの欠片",
        "ko": "파이어볼 조각"
    },
    "skill_4_piece": {
        "en": "Sticky Corruption Ball Piece",
        "ja": "ねばねば汚染球の欠片",
        "ko": "끈적한 오염 구체 조각"
    },
    "skill_5_piece": {
        "en": "Ball Lightning Piece",
        "ja": "ボールライトニングの欠片",
        "ko": "볼 라이트닝 조각"
    },
    "skill_6_piece": {
        "en": "Water Cannon Piece",
        "ja": "ウォーターキャノンの欠片",
        "ko": "물대포 조각"
    },
    "skill_7_piece": {
        "en": "Flame Burst Piece",
        "ja": "フレイムバーストの欠片",
        "ko": "플레임 버스트 조각"
    },
    "skill_8_piece": {
        "en": "Barrel Roll Piece",
        "ja": "バレルロールの欠片",
        "ko": "오크통 투척 조각"
    },
    "skill_9_piece": {
        "en": "Tornado Piece",
        "ja": "Tornadoの欠片",
        "ko": "토네이도 조각"
    }
}


def public_catalog():
    return [
        {"itemId": item_id, "itemType": metadata[0],
         "displayName": MAIL_ITEM_NAMES[item_id]["ko"], "names": MAIL_ITEM_NAMES[item_id],
         "maxQuantity": 10 if metadata[0] == "Rune" else
         30 if metadata[0] == "Energe" else 1_000_000}
        for item_id, metadata in sorted(MAIL_ITEMS.items())
    ]
