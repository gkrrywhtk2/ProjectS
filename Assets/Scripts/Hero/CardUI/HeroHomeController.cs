using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class HeroHomeController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroHome_HeroCard heroCardPrefab;
    [SerializeField] private Transform heroCardRoot;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private LocalizedFontManager localizedFontManager;

    [Header("Progression")]
    [SerializeField, Min(1)] private int maxHeroLevel = 10;
    [SerializeField, Min(1)] private int expPerLevel = 100;
    [SerializeField, Min(1)] private int debugExpAmount = 10;

    [Header("Upgrade Gold Cost")]
    [Tooltip("Excel-editable table (rank, baseGoldCost, increaseGoldCostPerLevel). Empty = Resources/Tables/HeroUpgradeGoldCost. The values below are only a fallback when the table is missing or invalid.")]
    [SerializeField] private TextAsset upgradeGoldCostCsv;
    [SerializeField, Min(0)] private int normalUpgradeGoldBase = 100;
    [SerializeField, Min(0)] private int normalUpgradeGoldIncreasePerLevel = 20;
    [SerializeField, Min(0)] private int rareUpgradeGoldBase = 150;
    [SerializeField, Min(0)] private int rareUpgradeGoldIncreasePerLevel = 30;
    [SerializeField, Min(0)] private int epicUpgradeGoldBase = 200;
    [SerializeField, Min(0)] private int epicUpgradeGoldIncreasePerLevel = 40;
    [SerializeField, Min(0)] private int legendUpgradeGoldBase = 300;
    [SerializeField, Min(0)] private int legendUpgradeGoldIncreasePerLevel = 50;

    Dictionary<string, HeroUpgradeGoldCostTable.Entry> upgradeGoldCostByRank;
    bool upgradeGoldCostTableLoaded;
    readonly List<HeroHome_HeroCard> spawnedCards = new();
    [SerializeField, FormerlySerializedAs("HeroDetail_UI")] private GameObject heroDetailRoot;
    [SerializeField] private HeroDetail heroDetail;
    GameObject detailReturnRoot;
    bool isRemoteHeroCommandSubmitting;

    private void Awake()
    {
        CacheReferences();
        LoadUpgradeGoldCostTable();
    }

    public void Open()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
    }

    // Button entry point: load hero progress data and rebuild the hero cards.
    public void RefreshHeroCards()
    {
        CacheReferences();
        LoadUpgradeGoldCostTable(); // picks up CSV edits whenever the hero screen is rebuilt
        EnsureHeroProgressManager();
        ClearHeroCards();

        if (heroManager == null || heroCardPrefab == null || heroCardRoot == null)
        {
            Debug.LogWarning("[HeroHomeController] Missing reference for hero card generation.", this);
            return;
        }

        HeroData[] heroDataCollection = heroManager.HeroDataSO;
        if (heroDataCollection == null)
        {
            return;
        }

        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroDataCollection);
        ApplyEquippedHeroToManager(userHeroCollectionData?.selectedHeroId, heroDataCollection);

        Dictionary<string, HeroProgressData> progressByHeroId = BuildProgressLookup(userHeroCollectionData);

        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null)
            {
                continue;
            }

            progressByHeroId.TryGetValue(heroData.HeroId, out HeroProgressData progressData);

            HeroHome_HeroCard card = Instantiate(heroCardPrefab, heroCardRoot);
            card.Init(heroData, progressData, GetMaxExp(progressData), maxHeroLevel, OpenHeroDetailFromHeroHome);
            ApplyLocalizedFonts(card.transform);
            spawnedCards.Add(card);
        }
    }

    public void OpenHeroDetail(string heroId)
    {
        OpenHeroDetail(heroId, null, true);
    }

    public void OpenHeroDetailFromHomeBasic(string heroId, GameObject returnRoot)
    {
        OpenHeroDetail(heroId, returnRoot, true);
    }

    public void CloseHeroDetail()
    {
        if (heroDetailRoot != null)
        {
            heroDetailRoot.SetActive(false);
        }

        if (detailReturnRoot != null)
        {
            detailReturnRoot.SetActive(true);
            detailReturnRoot = null;
        }
    }

    private void OpenHeroDetailFromHeroHome(string heroId)
    {
        OpenHeroDetail(heroId, null, true);
    }

    private void RefreshOpenHeroDetail(string heroId)
    {
        OpenHeroDetail(heroId, null, false);
    }

    private void OpenHeroDetail(string heroId, GameObject returnRoot, bool updateReturnRoot)
    {
        if (!TryCreateHeroDetailViewData(heroId, out HeroDetailViewData viewData))
        {
            return;
        }

        if (updateReturnRoot)
        {
            detailReturnRoot = returnRoot;
        }

        CacheHeroDetail();
        if (heroDetail == null)
        {
            Debug.LogWarning("[HeroHomeController] HeroDetail reference is missing.", this);
            return;
        }

        if (heroDetailRoot != null && !heroDetailRoot.activeSelf)
        {
            heroDetailRoot.SetActive(true);
        }

        heroDetail.Open(viewData, SelectHeroFromDetail, UpgradeHeroFromDetail, PurchaseHeroFromDetail);
    }

    public void AddHeroExp(string heroId)
    {
        AddHeroExp(heroId, debugExpAmount);
    }

    public void AddHeroExp(string heroId, int amount)
    {
        if (TryAddHeroExp(heroId, amount))
        {
            RefreshHeroCards();
        }
    }

    public bool TryAddHeroExp(string heroId, int amount)
    {
        // Stage/reward grants are not server commands yet.  Once HeroProgress
        // ownership is enabled, accepting a local EXP mutation would create a
        // cache-only value that the next authoritative refresh must discard.
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            Debug.LogWarning(
                "[RemoteEconomy] Local hero EXP grants are disabled until the server reward command is enabled.",
                this);
            return false;
        }

        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        HeroProgressData progressData = heroProgressManager.GetProgress(heroDataCollection, heroId);
        if (progressData == null || progressData.level >= maxHeroLevel)
        {
            return false;
        }

        bool added = heroProgressManager.TryAddExp(heroDataCollection, heroId, amount);
        if (added)
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes);
        }

        return added;
    }

    public void UpgradeHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            BeginRemoteHeroCommand(RemoteHeroCommand.Upgrade, heroId, false);
            return;
        }

        if (TryUpgradeHero(heroId))
        {
            UiAudioFeedback.Present(ProjectS.Audio.SoundId.UpgradeSuccess, UiAudioFeedback.Begin());
            RefreshHeroCards();
        }
    }

    public bool TryUpgradeHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            return false;
        }

        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        HeroProgressData progressData = heroProgressManager.GetProgress(heroDataCollection, heroId);
        HeroData heroData = FindHeroData(heroDataCollection, heroId);
        if (progressData == null || heroData == null)
        {
            return false;
        }

        int maxExp = GetMaxExp(progressData);
        if (progressData.level >= maxHeroLevel || progressData.exp < maxExp)
        {
            return false;
        }

        int upgradeGoldCost = GetUpgradeGoldCost(heroData.rank, progressData.level);
        if (!TrySpendUpgradeGold(upgradeGoldCost))
        {
            return false;
        }

        bool didUpgrade = heroProgressManager.TryUpgrade(heroDataCollection, heroId, maxExp, maxHeroLevel);
        if (didUpgrade && IsSelectedHero(heroDataCollection, heroId))
        {
            progressData = heroProgressManager.GetProgress(heroDataCollection, heroId);
            ApplyEquippedHeroToManager(heroId, heroDataCollection, progressData);
        }

        if (didUpgrade)
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes | PlayerDataDomain.Wallet);
        }

        return didUpgrade;
    }

    public void SetHeroOwned(string heroId, bool isOwned)
    {
        if (TrySetHeroOwned(heroId, isOwned))
        {
            RefreshHeroCards();
        }
    }

    public void UnlockHero(string heroId)
    {
        SetHeroOwned(heroId, true);
    }

    public void LockHero(string heroId)
    {
        SetHeroOwned(heroId, false);
    }

    public bool TrySetHeroOwned(string heroId, bool isOwned)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            Debug.LogWarning(
                "[RemoteEconomy] Direct local hero ownership changes are disabled while HeroProgress is server-owned.",
                this);
            return false;
        }

        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        bool changed = heroProgressManager.TrySetOwned(heroDataCollection, heroId, isOwned);
        if (changed)
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes);
        }

        return changed;
    }

    public void PurchaseHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild || IsTestServerHeroPurchase(heroId))
        {
            BeginRemoteHeroCommand(RemoteHeroCommand.Purchase, heroId, false);
            return;
        }

        if (TryPurchaseHero(heroId))
        {
            UiAudioFeedback.Present(ProjectS.Audio.SoundId.PurchaseSuccess, UiAudioFeedback.Begin());
            RefreshHeroCards();
        }
    }

    public bool TryPurchaseHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            return false;
        }

        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        HeroData heroData = FindHeroData(heroDataCollection, heroId);
        HeroProgressData progressData = heroProgressManager.GetProgress(heroDataCollection, heroId);
        if (heroData == null || progressData == null || progressData.isOwned)
        {
            return false;
        }

        int purchasePrice = Mathf.Max(0, heroData.price);
        if (!TrySpendPurchaseGem(purchasePrice))
        {
            return false;
        }

        bool didPurchase = heroProgressManager.TrySetOwned(heroDataCollection, heroId, true);
        if (!didPurchase && currencyManager != null)
        {
            currencyManager.AddGem(purchasePrice);
        }

        if (didPurchase)
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes | PlayerDataDomain.Wallet);
            PlayerDataCoordinator.TryRequestServerSnapshotSave(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
        }

        return didPurchase;
    }

    public void EquipHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            BeginRemoteHeroCommand(RemoteHeroCommand.Select, heroId, false);
            return;
        }

        if (TryEquipHero(heroId))
        {
            RefreshHeroCards();
        }
    }

    public bool TryEquipHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            return false;
        }

        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        bool isEquipped = heroProgressManager.TryEquip(heroDataCollection, heroId);
        if (isEquipped)
        {
            HeroProgressData progressData = heroProgressManager.GetProgress(heroDataCollection, heroId);
            ApplyEquippedHeroToManager(heroId, heroDataCollection, progressData);
        }

        if (isEquipped)
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes);
        }

        return isEquipped;
    }

    private void SelectHeroFromDetail(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            BeginRemoteHeroCommand(RemoteHeroCommand.Select, heroId, true);
            return;
        }

        if (!TryEquipHero(heroId))
        {
            return;
        }

        RefreshHeroCards();
        RefreshOpenHeroDetail(heroId);
    }

    private void UpgradeHeroFromDetail(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            BeginRemoteHeroCommand(RemoteHeroCommand.Upgrade, heroId, true);
            return;
        }

        if (!TryUpgradeHero(heroId))
        {
            return;
        }

        UiAudioFeedback.Present(ProjectS.Audio.SoundId.UpgradeSuccess, UiAudioFeedback.Begin());
        RefreshHeroCards();
        RefreshOpenHeroDetail(heroId);
    }

    private void PurchaseHeroFromDetail(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild || IsTestServerHeroPurchase(heroId))
        {
            BeginRemoteHeroCommand(RemoteHeroCommand.Purchase, heroId, true);
            return;
        }

        if (!TryPurchaseHero(heroId))
        {
            return;
        }

        UiAudioFeedback.Present(ProjectS.Audio.SoundId.PurchaseSuccess, UiAudioFeedback.Begin());
        RefreshHeroCards();
        RefreshOpenHeroDetail(heroId);
    }

    public void UnequipHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            BeginRemoteHeroCommand(RemoteHeroCommand.ClearSelection, string.Empty, false);
            return;
        }

        if (TryUnequipHero(heroId))
        {
            RefreshHeroCards();
        }
    }

    public bool TryUnequipHero(string heroId)
    {
        if (RemoteEconomyCoordinator.IsHeroProgressEnabledForCurrentBuild)
        {
            return false;
        }

        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        bool unequipped = heroProgressManager.TryUnequip(heroDataCollection, heroId);
        if (unequipped)
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes);
        }

        return unequipped;
    }

    enum RemoteHeroCommand
    {
        Purchase,
        Upgrade,
        Select,
        ClearSelection
    }

    static bool IsTestServerHeroPurchase(string heroId) =>
        BackendSession.UsesGooglePlayTestServerOwnedGem
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayTestHeroPurchase == true
        && GooglePlayTestHeroCatalog.TryGetCost(heroId, GooglePlayTestHeroCatalog.CurrentVersion, out _)
        && (heroId == "hero_cozic"
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayTestHeroPurchaseAllHeroes == true);

    void BeginRemoteHeroCommand(RemoteHeroCommand command, string heroId, bool refreshOpenDetail)
    {
        if (isRemoteHeroCommandSubmitting)
        {
            return;
        }

        _ = ExecuteRemoteHeroCommandAsync(command, heroId, refreshOpenDetail);
    }

    async System.Threading.Tasks.Task ExecuteRemoteHeroCommandAsync(
        RemoteHeroCommand command,
        string heroId,
        bool refreshOpenDetail)
    {
        UiAudioTicket audioTicket = UiAudioFeedback.Begin();
        isRemoteHeroCommandSubmitting = true;
        try
        {
            RemoteEconomyCoordinator coordinator = RemoteEconomyCoordinator.GetOrCreate();
            RemoteEconomyCommandResult result = command switch
            {
                RemoteHeroCommand.Purchase => IsTestServerHeroPurchase(heroId)
                    ? await coordinator.PurchaseTestHeroAsync(heroId)
                    : await coordinator.PurchaseHeroAsync(heroId),
                RemoteHeroCommand.Upgrade => await coordinator.UpgradeHeroAsync(heroId),
                RemoteHeroCommand.Select => await coordinator.SelectHeroAsync(heroId),
                RemoteHeroCommand.ClearSelection => await coordinator.SelectHeroAsync(string.Empty),
                _ => RemoteEconomyCommandResult.Failure("INVALID_ARGUMENT", null)
            };

            if (!result.IsSuccess)
            {
                if (string.Equals(result.ErrorCode, "INSUFFICIENT_CURRENCY", System.StringComparison.Ordinal)
                    && (command == RemoteHeroCommand.Purchase || command == RemoteHeroCommand.Upgrade))
                {
                    if (currencyManager == null) currencyManager = FindFirstObjectByType<CurrencyManager>();
                    currencyManager?.NotifyInsufficientCurrency(command == RemoteHeroCommand.Purchase
                        ? CurrencyKind.Gem : CurrencyKind.Gold);
                    ToastMessage.Instance?.ShowNotEnoughCurrency();
                }
                Debug.LogWarning(
                    $"[RemoteEconomy] {command} hero command was not accepted: " +
                    $"{result.ErrorCode ?? "unknown_error"}.",
                    this);
                RefreshHeroCards();
                return;
            }

            if (this != null && isActiveAndEnabled && result.IsSuccess)
            {
                if (command == RemoteHeroCommand.Purchase) UiAudioFeedback.Present(ProjectS.Audio.SoundId.PurchaseSuccess, audioTicket);
                else if (command == RemoteHeroCommand.Upgrade) UiAudioFeedback.Present(ProjectS.Audio.SoundId.UpgradeSuccess, audioTicket);
            }
            RefreshHeroCards();
            if (refreshOpenDetail && !string.IsNullOrWhiteSpace(heroId))
            {
                RefreshOpenHeroDetail(heroId);
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning($"[RemoteEconomy] {command} hero command could not be confirmed.\n" + exception, this);
        }
        finally
        {
            isRemoteHeroCommandSubmitting = false;
        }
    }

    public void SaveHeroProgress()
    {
        Save();
    }

    public void LoadHeroProgress()
    {
        Load();
    }

    public void Save()
    {
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes);
    }

    public void Load()
    {
        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return;
        }

        PlayerDataCoordinator.TryRequestLoad(PlayerDataDomain.Heroes);
    }

    private void ClearHeroCards()
    {
        foreach (HeroHome_HeroCard card in spawnedCards)
        {
            if (card != null)
            {
                Destroy(card.gameObject);
            }
        }

        spawnedCards.Clear();
    }

    private Dictionary<string, HeroProgressData> BuildProgressLookup(UserHeroCollectionData data)
    {
        Dictionary<string, HeroProgressData> lookup = new();

        if (data == null || data.heroes == null)
        {
            return lookup;
        }

        foreach (HeroProgressData heroProgressData in data.heroes)
        {
            if (heroProgressData == null || string.IsNullOrWhiteSpace(heroProgressData.heroId))
            {
                continue;
            }

            lookup[heroProgressData.heroId] = heroProgressData;
        }

        return lookup;
    }

    private int GetMaxExp(HeroProgressData progressData)
    {
        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        return Mathf.Max(1, level * expPerLevel);
    }

    private bool TryGetHeroDataCollection(out HeroData[] heroDataCollection)
    {
        CacheReferences();
        EnsureHeroProgressManager();

        heroDataCollection = heroManager != null ? heroManager.HeroDataSO : null;
        return heroDataCollection != null;
    }

    private bool IsSelectedHero(HeroData[] heroDataCollection, string heroId)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroDataCollection);
        return userHeroCollectionData != null &&
            string.Equals(userHeroCollectionData.selectedHeroId, heroId, System.StringComparison.Ordinal);
    }

    private void ApplyEquippedHeroToManager(string heroId, HeroData[] heroDataCollection)
    {
        HeroProgressData progressData = heroProgressManager.GetProgress(heroDataCollection, heroId);
        ApplyEquippedHeroToManager(heroId, heroDataCollection, progressData);
    }

    private void ApplyEquippedHeroToManager(string heroId, HeroData[] heroDataCollection, HeroProgressData progressData)
    {
        if (heroManager == null || heroDataCollection == null || string.IsNullOrWhiteSpace(heroId))
        {
            return;
        }

        if (heroManager.TrySetSelectedHeroId(heroId, false))
        {
            heroManager.ApplySelectedHeroData(progressData);
        }
    }

    private bool TryCreateHeroDetailViewData(string heroId, out HeroDetailViewData viewData)
    {
        viewData = null;

        if (string.IsNullOrWhiteSpace(heroId) || !TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        int heroIndex = FindHeroIndex(heroDataCollection, heroId);
        if (heroIndex < 0)
        {
            return false;
        }

        HeroData heroData = heroDataCollection[heroIndex];
        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroDataCollection);
        Dictionary<string, HeroProgressData> progressByHeroId = BuildProgressLookup(userHeroCollectionData);
        progressByHeroId.TryGetValue(heroId, out HeroProgressData progressData);

        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        int exp = progressData != null ? Mathf.Max(0, progressData.exp) : 0;
        int maxExp = GetMaxExp(progressData);
        bool isMaxLevel = level >= maxHeroLevel;
        bool isUpgradeReady = !isMaxLevel && exp >= maxExp;
        SkillDefinitionSO startingSkillDefinition = FindStartingSkillDefinition(heroData);
        int attackPower = HeroGrowthStatCalculator.GetAttackPower(heroData, progressData);
        int nextAttackPower = HeroGrowthStatCalculator.GetAttackPower(heroData, level + 1);
        int upgradeGoldCost = GetUpgradeGoldCost(heroData.rank, level);
        bool hasEnoughUpgradeGold = HasEnoughUpgradeGold(upgradeGoldCost);
        int purchasePrice = Mathf.Max(0, heroData.price);
        bool hasEnoughPurchaseGem = HasEnoughPurchaseGem(purchasePrice);
        bool canUpgrade = isUpgradeReady && hasEnoughUpgradeGold && !isMaxLevel;

        viewData = new HeroDetailViewData
        {
            heroId = heroData.HeroId,
            heroIndex = heroIndex,
            displayName = heroData.HeroName,
            displayNameLocalization = heroData.LocalizedName,
            characterImage = heroData.CardImage,
            isOwned = progressData != null && progressData.isOwned,
            isEquipped = userHeroCollectionData != null && string.Equals(userHeroCollectionData.selectedHeroId, heroId, System.StringComparison.Ordinal),
            isUpgradeReady = isUpgradeReady,
            isMaxLevel = isMaxLevel,
            canPreviewUpgradeStats = canUpgrade,
            hasEnoughUpgradeGold = hasEnoughUpgradeGold,
            hasEnoughPurchaseGem = hasEnoughPurchaseGem,
            level = level,
            exp = exp,
            maxExp = maxExp,
            maxLevel = maxHeroLevel,
            upgradeGoldCost = upgradeGoldCost,
            purchasePrice = purchasePrice,
            progress = isMaxLevel ? 1f : Mathf.Clamp01((float)exp / maxExp),
            progressText = GetProgressText(exp, maxExp, isMaxLevel),
            rank = heroData.rank,
            badgeIconIndex = isMaxLevel ? 1 : 0,
            skillIcon = startingSkillDefinition != null ? startingSkillDefinition.Icon : null,
            skillBorderColor = startingSkillDefinition != null ? NormalizeColor(startingSkillDefinition.IconColor) : Color.white,
            hasSkillPresentation = startingSkillDefinition != null,
            skillDisplayName = startingSkillDefinition != null ? GetSkillDisplayName(startingSkillDefinition) : default,
            skillDescription = startingSkillDefinition != null ? startingSkillDefinition.DetailDescription : default,
            baseAttackPower = attackPower,
            nextAttackPower = nextAttackPower,
            attackSpeed = heroData.AttackSpeed,
            criticalChance = heroData.CriticalChance,
            criticalDamage = heroData.CriticalDamage
        };

        return true;
    }

    private static TraitLocalizationEntry GetSkillDisplayName(SkillDefinitionSO skillDefinition)
    {
        TraitLocalizationEntry displayName = skillDefinition.DisplayName;
        if (!string.IsNullOrEmpty(displayName.TableKey) && !string.IsNullOrEmpty(displayName.Key))
        {
            return displayName;
        }

        return skillDefinition.AcquirePresentation.Title;
    }

    private static HeroData FindHeroData(HeroData[] heroDataCollection, string heroId)
    {
        if (heroDataCollection == null || string.IsNullOrWhiteSpace(heroId))
        {
            return null;
        }

        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null)
            {
                continue;
            }

            if (string.Equals(heroData.HeroId, heroId, System.StringComparison.Ordinal))
            {
                return heroData;
            }
        }

        return null;
    }

    private static int FindHeroIndex(HeroData[] heroDataCollection, string heroId)
    {
        if (heroDataCollection == null || string.IsNullOrWhiteSpace(heroId))
        {
            return -1;
        }

        for (int i = 0; i < heroDataCollection.Length; i++)
        {
            HeroData heroData = heroDataCollection[i];
            if (heroData == null)
            {
                continue;
            }

            if (string.Equals(heroData.HeroId, heroId, System.StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private int GetUpgradeGoldCost(HeroData.Rank rank, int level)
    {
        int safeLevel = Mathf.Max(1, level);
        // Server-published value wins: the server is what actually charges, this keeps the UI honest.
        if (ServerBalanceCache.TryGetHeroUpgradeGold(rank.ToString(), safeLevel, out int serverCost))
        {
            return Mathf.Max(0, serverCost);
        }

        GetUpgradeGoldCostParameters(rank, out int baseCost, out int increasePerLevel);
        return Mathf.Max(0, baseCost + increasePerLevel * (safeLevel - 1));
    }

    private void LoadUpgradeGoldCostTable()
    {
        upgradeGoldCostTableLoaded = true;
        TextAsset source = upgradeGoldCostCsv != null ? upgradeGoldCostCsv : HeroUpgradeGoldCostTable.LoadDefaultAsset();
        if (source == null)
        {
            upgradeGoldCostByRank = null;
            return;
        }

        if (!HeroUpgradeGoldCostTable.TryParse(source.text, out upgradeGoldCostByRank))
        {
            Debug.LogWarning($"[HeroHomeController] Failed to parse hero upgrade gold cost CSV: {source.name}. Using inspector fallback values.", this);
            upgradeGoldCostByRank = null;
        }
    }

    private void GetUpgradeGoldCostParameters(HeroData.Rank rank, out int baseCost, out int increasePerLevel)
    {
        if (!upgradeGoldCostTableLoaded)
        {
            LoadUpgradeGoldCostTable();
        }

        if (upgradeGoldCostByRank != null
            && upgradeGoldCostByRank.TryGetValue(rank.ToString(), out HeroUpgradeGoldCostTable.Entry entry))
        {
            baseCost = entry.BaseGoldCost;
            increasePerLevel = entry.IncreaseGoldCostPerLevel;
            return;
        }

        switch (rank)
        {
            case HeroData.Rank.Rare:
                baseCost = rareUpgradeGoldBase;
                increasePerLevel = rareUpgradeGoldIncreasePerLevel;
                return;
            case HeroData.Rank.Epic:
                baseCost = epicUpgradeGoldBase;
                increasePerLevel = epicUpgradeGoldIncreasePerLevel;
                return;
            case HeroData.Rank.Legend:
                baseCost = legendUpgradeGoldBase;
                increasePerLevel = legendUpgradeGoldIncreasePerLevel;
                return;
            default:
                baseCost = normalUpgradeGoldBase;
                increasePerLevel = normalUpgradeGoldIncreasePerLevel;
                return;
        }
    }

    private SkillDefinitionSO FindStartingSkillDefinition(HeroData heroData)
    {
        if (heroData == null || heroData.StartingSkills == null || heroData.StartingSkills.Count == 0)
        {
            return null;
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillManager == null)
        {
            return null;
        }

        foreach (HeroStartingSkillState startingSkill in heroData.StartingSkills)
        {
            SkillDefinitionSO skillDefinition = skillManager.FindSkillDefinition(startingSkill.SkillId);
            if (skillDefinition != null)
            {
                return skillDefinition;
            }
        }

        return null;
    }

    private static string GetProgressText(int exp, int maxExp, bool isMaxLevel)
    {
        if (isMaxLevel)
        {
            return "MAX";
        }

        return $"{exp}/{maxExp}";
    }

    private void CacheHeroDetail()
    {
        if (heroDetail != null)
        {
            return;
        }

        if (heroDetailRoot != null)
        {
            heroDetail = heroDetailRoot.GetComponentInChildren<HeroDetail>(true);
        }

        if (heroDetail != null)
        {
            return;
        }

        HeroDetail[] heroDetails = Resources.FindObjectsOfTypeAll<HeroDetail>();
        foreach (HeroDetail target in heroDetails)
        {
            if (target != null && target.gameObject.scene.IsValid())
            {
                heroDetail = target;
                return;
            }
        }
    }

    private void CacheReferences()
    {
        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (heroProgressManager == null)
        {
            heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = GetComponentInParent<LocalizedFontManager>();
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
        }

        CacheHeroDetail();
    }

    private void ApplyLocalizedFonts(Transform root)
    {
        if (root == null)
        {
            return;
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = GetComponentInParent<LocalizedFontManager>();
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
        }

        localizedFontManager?.ApplyFonts(root);
    }

    private bool TrySpendUpgradeGold(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (currencyManager == null)
        {
            Debug.LogWarning("[HeroHomeController] CurrencyManager reference is missing.", this);
            return false;
        }

        return currencyManager.TrySpendGold(amount);
    }

    private bool TrySpendPurchaseGem(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (currencyManager == null)
        {
            Debug.LogWarning("[HeroHomeController] CurrencyManager reference is missing.", this);
            return false;
        }

        return currencyManager.TrySpendGem(amount);
    }

    private bool HasEnoughUpgradeGold(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        return currencyManager != null && currencyManager.Gold >= amount;
    }

    private bool HasEnoughPurchaseGem(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        return currencyManager != null && currencyManager.Gem >= amount;
    }

    private static Color NormalizeColor(Color color)
    {
        if (color == default)
        {
            return Color.white;
        }

        if (color.a <= 0f)
        {
            color.a = 1f;
        }

        return color;
    }

    private void EnsureHeroProgressManager()
    {
        if (heroProgressManager != null)
        {
            return;
        }

        heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        if (heroProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(HeroProgressManager));
            heroProgressManager = managerObject.AddComponent<HeroProgressManager>();
        }
    }
}
