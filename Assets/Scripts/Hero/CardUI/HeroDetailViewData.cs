using UnityEngine;

public class HeroDetailViewData
{
    public string heroId;
    public string displayName;
    public Sprite characterImage;

    public bool isOwned;
    public bool isEquipped;
    public bool isUpgradeReady;
    public bool isMaxLevel;

    public int level;
    public int exp;
    public int maxExp;
    public int maxLevel;
    public float progress;
    public string progressText;

    public int rankIndex;
    public int badgeIconIndex;

    public int baseAttackPower;
    public float attackSpeed;
    public float criticalChance;
    public float criticalDamage;
}
