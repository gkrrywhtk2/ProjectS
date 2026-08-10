using UnityEngine;

public class HeroDetailViewData
{
    public string heroId;
    public int heroIndex;
    public string displayName;
    public TraitLocalizationEntry displayNameLocalization;
    public Sprite characterImage;

    public bool isOwned;
    public bool isEquipped;
    public bool isUpgradeReady;
    public bool isMaxLevel;
    public bool canPreviewUpgradeStats;
    public bool hasEnoughUpgradeGold;
    public bool hasEnoughPurchaseGem;

    public int level;
    public int exp;
    public int maxExp;
    public int maxLevel;
    public int upgradeGoldCost;
    public int purchasePrice;
    public float progress;
    public string progressText;

    public HeroData.Rank rank;
    public int badgeIconIndex;
    public Sprite skillIcon;
    public Color skillBorderColor;
    public bool hasSkillPresentation;
    public TraitLocalizationEntry skillDisplayName;
    public TraitLocalizationEntry skillDescription;

    public int baseAttackPower;
    public int nextAttackPower;
    public float attackSpeed;
    public float criticalChance;
    public float criticalDamage;
}
