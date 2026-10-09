"""Server supported mailbox rewards. The portal reads this catalog at runtime."""

MAIL_ITEMS = {
    "gold": ("Gold", None),
    "gem": ("Gem", None),
    "energe": ("Energe", None),
    "normal_key": ("NormalKey", None),
    "epic_key": ("EpicKey", None),
    "dungeon_key": ("DungeonKey", None),
    "hero_enerzen_exp": ("HeroExp", "hero_enerzen"),
    **{f"skill_{skill_id}_piece": ("SkillPiece", skill_id)
       for skill_id in (0, 1, 3, 4, 5, 6, 7, 8, 9, 10)},
    **{f"rune_{rune_id}": ("Rune", rune_id)
       for rune_id in ("100101", "100102", "100103", "100104", "100105",
                       "100106", "101101", "102101", "103101")},
}


def public_catalog():
    return [
        {"itemId": item_id, "itemType": metadata[0],
         "maxQuantity": 10 if metadata[0] == "Rune" else
         30 if metadata[0] == "Energe" else 1_000_000}
        for item_id, metadata in sorted(MAIL_ITEMS.items())
    ]
