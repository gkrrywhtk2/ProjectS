using Screen = UnityEngine.Device.Screen;
using System;
using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public sealed class PlayerPublicProfilePopup : MonoBehaviour
{
    public const string ResourcePath = "UI/PlayerPublicProfilePopup";
    public RectTransform safeArea;
    public RectTransform panel;
    public CanvasGroup entrance;
    public Button closeButton, backdropButton, retryButton;
    public TMP_Text title, nameLabel, playerLevel, countryLabel, heroTitle, heroName, heroLevel, heroRarity;
    public TMP_Text runesTitle, effectsTitle, effectsText, statusLabel, saveLabel;
    public Image flag, heroImage;
    public UserIcon profileIcon;
    public GameObject loadoutBody;
    public GameObject runeLoadoutBody;
    public TMP_Text recordCaption, recordStatus;
    public GridLayoutGroup recordSkillGrid;
    public PublicProfileRecordSkillView[] recordSkills;
    public SkillDefinitionSO[] skills;
    public RuneInfo_HeroDetail runeInfo;
    public RectTransform runeInfoPanel;
    public Button runeInfoCloseButton, runeInfoBackdropButton;
    public PublicProfileRuneSlotView[] runeSlots;
    public GridLayoutGroup runeGrid;
    public HeroData[] heroes;
    public RuneData[] runes;
    public ProfileIconDefinitionSO[] profiles;
    PlayerPublicProfileClient client;
    BossRankingEntry target;
    PlayerPublicProfileResponse displayed;
    PublicRuneSlot detail;
    LocalizedFontManager localizedFontManager;
    LayoutElement runeGridLayout;
    string statusKey, statusFallback, savedKey, savedFallback;
    int generation;
    int lastLayoutScreenWidth = -1, lastLayoutScreenHeight = -1;
    Rect lastLayoutSafeArea;
    Vector2 lastLayoutSize, lastRuneInfoSize;
    float lastPanelWidth;
    float lastRecordSkillWidth = -1f;
    bool loading;
    static string L(string key, string fallback, params object[] arguments) => PublicProfileLocalization.Get(key, fallback, arguments);

    void Awake()
    {
        client ??= new PlayerPublicProfileClient();
        closeButton.onClick.AddListener(Close);
        backdropButton.onClick.AddListener(Close);
        retryButton.onClick.AddListener(() => Refresh(true));
        runeInfoCloseButton.onClick.AddListener(CloseRune);
        runeInfoBackdropButton.onClick.AddListener(CloseRune);
        foreach (Graphic graphic in profileIcon.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        nameLabel.richText = false;
    }

    void OnEnable()
    {
        BackendSession.StateChanged += SessionChanged;
        LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
        lastLayoutScreenWidth = -1;
        ApplySafeArea();
        RefreshLocalizedContent();
    }

    void OnDisable()
    {
        generation++;
        loading = false;
        client?.CancelPending();
        CloseRune();
        BackendSession.StateChanged -= SessionChanged;
        LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
    }

    void OnDestroy() => client?.Dispose();
    void SessionChanged(BackendSessionState _) => Close();
    void LocaleChanged(Locale _) => RefreshLocalizedContent();

    void ApplyFonts()
    {
        if (localizedFontManager == null) localizedFontManager = GetComponentInParent<LocalizedFontManager>(true);
        if (localizedFontManager == null) localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
        localizedFontManager?.ApplyFonts(transform);
    }

    void RefreshLocalizedContent()
    {
        ApplyLabels();
        if (displayed != null)
        {
            BindIdentity(displayed.profile);
            BindLoadout(displayed.loadout);
        }
        else if (target != null) BindPreviewIdentity();
        BindRecordLoadout();
        RefreshMessages();
        ApplyFonts();
    }

    void SetStatus(string key, string fallback = "")
    {
        statusKey = key; statusFallback = fallback;
        RefreshMessages();
    }

    void SetSaved(string key, string fallback = "")
    {
        savedKey = key; savedFallback = fallback;
        RefreshMessages();
    }

    void RefreshMessages()
    {
        statusLabel.gameObject.SetActive(!string.IsNullOrEmpty(statusKey));
        statusLabel.text = string.IsNullOrEmpty(statusKey) ? "" : L(statusKey, statusFallback);
        saveLabel.text = string.IsNullOrEmpty(savedKey) ? "" : L(savedKey, savedFallback);
    }

    void BindPreviewIdentity() => BindIdentity(new PublicPlayerIdentity { playerId = target.playerId,
        displayName = target.displayName, countryCode = target.countryCode, profileIconId = target.profileIconId });

    void Update()
    {
        ApplySafeArea();
        if (BackPressed())
        {
            if (runeInfo.gameObject.activeSelf) CloseRune();
            else Close();
        }
    }

    static bool BackPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current?.escapeKey.wasPressedThisFrame == true;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Escape);
#else
        return false;
#endif
    }

    void ApplySafeArea()
    {
        if (Screen.width <= 0 || Screen.height <= 0) return;
        Rect area = Screen.safeArea;
        Vector2 runeInfoSize = runeInfoPanel != null ? runeInfoPanel.sizeDelta : Vector2.zero;
        if (lastLayoutScreenWidth == Screen.width && lastLayoutScreenHeight == Screen.height
            && lastLayoutSafeArea.Equals(area) && lastLayoutSize == safeArea.rect.size
            && lastRuneInfoSize == runeInfoSize && Mathf.Approximately(lastPanelWidth, panel.rect.width)
            && Mathf.Approximately(lastRecordSkillWidth, recordSkillGrid != null ? recordSkillGrid.GetComponent<RectTransform>().rect.width : 0f))
            return;

        safeArea.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
        safeArea.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
        safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        panel.sizeDelta = new Vector2(Mathf.Min(1060, safeArea.rect.width * .92f), Mathf.Min(1780, safeArea.rect.height * .88f));
        if (runeInfoPanel != null)
        {
            var runeSafeArea = (RectTransform)runeInfoPanel.parent;
            runeSafeArea.anchorMin = safeArea.anchorMin; runeSafeArea.anchorMax = safeArea.anchorMax;
            runeSafeArea.offsetMin = runeSafeArea.offsetMax = Vector2.zero;
            float scale = Mathf.Min(2, safeArea.rect.width * .9f / runeInfoPanel.sizeDelta.x,
                safeArea.rect.height * .88f / runeInfoPanel.sizeDelta.y);
            runeInfoPanel.localScale = Vector3.one * Mathf.Max(.1f, scale);
        }
        if (runeGrid != null && panel.rect.width > 0)
        {
            float cell = Mathf.Min(200, Mathf.Max(100, (panel.rect.width - 148) / 3));
            runeGrid.cellSize = new Vector2(cell, cell);
            if (runeGridLayout == null) runeGridLayout = runeGrid.GetComponent<LayoutElement>();
            if (runeGridLayout != null)
                runeGridLayout.minHeight = runeGridLayout.preferredHeight = cell * 2 + runeGrid.spacing.y;
        }
        if (recordSkillGrid != null && recordSkills != null)
        {
            float width = recordSkillGrid.GetComponent<RectTransform>().rect.width;
            if (width > 0f)
            {
                float cell = Mathf.Max(1f, (width - recordSkillGrid.spacing.x * 4f) / 5f);
                recordSkillGrid.cellSize = new Vector2(cell, 190f);
                foreach (var slot in recordSkills) if (slot != null) slot.FitFrame(cell);
            }
        }

        lastLayoutScreenWidth = Screen.width;
        lastLayoutScreenHeight = Screen.height;
        lastLayoutSafeArea = area;
        lastLayoutSize = safeArea.rect.size;
        lastRuneInfoSize = runeInfoSize;
        lastPanelWidth = panel.rect.width;
        lastRecordSkillWidth = recordSkillGrid != null ? recordSkillGrid.GetComponent<RectTransform>().rect.width : 0f;
    }

    public void Show(BossRankingEntry entry)
    {
        if (entry == null || string.IsNullOrEmpty(entry.playerId)) return;
        if (gameObject.activeSelf && target?.playerId == entry.playerId
            && target.seasonId == entry.seasonId && target.recordId == entry.recordId
            && target.score == entry.score) return;
        client ??= new PlayerPublicProfileClient();
        client.CancelPending();
        generation++;
        loading = false;
        target = CopyEntry(entry);
        displayed = null;
        detail = null;
        statusKey = "profile.loading"; statusFallback = "Loading profile…";
        savedKey = savedFallback = null;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        ApplyLabels();
        BindPreviewIdentity();
        loadoutBody.SetActive(true);
        heroImage.enabled = false;
        heroName.text = effectsText.text = "—";
        heroLevel.text = heroRarity.text = string.Empty;
        foreach (var slot in runeSlots) slot.Bind(null, null, null);
        if (runeLoadoutBody != null) runeLoadoutBody.SetActive(false);
        BindRecordLoadout();
        CloseRune();
        saveLabel.text = "";
        StopAllCoroutines();
        StartCoroutine(Reveal());
        Refresh(false);
    }

    IEnumerator Reveal()
    {
        entrance.alpha = 0;
        for (float t = 0; t < .16f; t += Time.unscaledDeltaTime)
        {
            entrance.alpha = Mathf.Clamp01(t / .16f);
            yield return null;
        }
        entrance.alpha = 1;
    }

    public void Close()
    {
        StopAllCoroutines();
        gameObject.SetActive(false);
    }

    async void Refresh(bool force)
    {
        if (loading || target == null) return;
        int request = ++generation;
        loading = true;
        retryButton.gameObject.SetActive(false);
        SetStatus("profile.loading", "Loading profile…");
        bool savePending = false;
        try
        {
            if (target.playerId == BackendSession.HandshakeResult?.Bootstrap?.state?.playerId
                && RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
                savePending = !await RemoteEconomyCoordinator.GetOrCreate().FlushLoadoutSaveAsync();
            if (!IsCurrent(request)) return;
            var response = await client.LoadAsync(target.playerId, force);
            if (!IsCurrent(request)) return;
            Render(response);
            if (savePending) SetSaved("profile.pending", "Changes pending save");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            if (!IsCurrent(request)) return;
            bool missing = exception is RemotePlayerApiException api && api.ErrorCode == "PLAYER_NOT_FOUND";
            if (!missing && client.TryGetCached(target.playerId, out var cached))
            {
                Render(cached);
                SetSaved("profile.cached", "Previously loaded profile");
            }
            SetStatus(missing ? "profile.missing" : "profile.failed",
                missing ? "Profile unavailable." : "Could not load. Please retry.");
            retryButton.gameObject.SetActive(!missing);
            Debug.LogWarning("[PublicProfile] " + exception.Message, this);
        }
        finally { if (request == generation) loading = false; }
    }

    bool IsCurrent(int request) => this != null && isActiveAndEnabled && request == generation;

    void BindIdentity(PublicPlayerIdentity profile)
    {
        nameLabel.text = string.IsNullOrWhiteSpace(profile.displayName) ? L("profile.defaultName", "Player") : profile.displayName;
        playerLevel.text = profile.playerLevel > 0
            ? L("profile.playerLevel", "Player Lv. {0}", profile.playerLevel) : "";
        flag.sprite = BossCountryFlags.Get(profile.countryCode);
        flag.type = Image.Type.Simple;
        flag.enabled = flag.sprite != null;
        countryLabel.text = PublicProfilePresentation.Country(profile.countryCode);
        var definition = profiles.FirstOrDefault(item => item != null && item.IconId == profile.profileIconId)
            ?? profiles.FirstOrDefault(item => item != null);
        profileIcon.SetDefinition(definition);
        profileIcon.SetState(true, false, false);
    }

    void ApplyLabels()
    {
        title.text = L("profile.title", "PLAYER PROFILE");
        retryButton.GetComponentInChildren<TMP_Text>(true).text = L("profile.retry", "RETRY");
        heroTitle.text = L("profile.heroAndSkills", "HERO & SKILLS");
        runesTitle.text = target != null ? L("profile.savedRunes", "LATEST SAVED RUNES")
            : L("profile.equippedRunes", "EQUIPPED RUNES");
        effectsTitle.text = L("profile.runeBonuses", "RUNE BONUSES");
    }

    public void Render(PlayerPublicProfileResponse response)
    {
        displayed = response;
        retryButton.gameObject.SetActive(false);
        SetSaved(target != null ? "profile.savedRunes" : "profile.saved",
            target != null ? "Latest saved runes" : "Latest saved loadout");
        if (response.loadout?.HasHero == true) SetStatus(null);
        else if (response.loadout?.status == "NO_SELECTED_HERO") SetStatus("profile.noHero", "No hero selected.");
        else SetStatus("profile.loadoutUnavailable", "Loadout unavailable.");
        RefreshLocalizedContent();
    }

    void BindLoadout(PublicPlayerLoadout loadout)
    {
        loadoutBody.SetActive(loadout?.HasHero == true || target != null);
        if (runeLoadoutBody != null) runeLoadoutBody.SetActive(loadout?.HasHero == true);
        if (loadout?.HasHero != true)
        {
            CloseRune();
            return;
        }
        if (!HasRecordedLoadout()) BindHero(loadout.selectedHero.heroId, loadout.selectedHero.heroLevel);
        if (target != null)
        {
            HeroData savedHero = heroes.FirstOrDefault(item => item != null && item.HeroId == loadout.selectedHero.heroId);
            runesTitle.text = L("profile.savedRunesFor", "Saved runes · {0}", savedHero != null
                ? savedHero.HeroName : L("profile.unknownHero", "Unknown hero"));
        }
        for (int i = 0; i < runeSlots.Length; i++)
        {
            var slot = loadout.slots?.FirstOrDefault(item => item != null && item.slotIndex == i);
            var rune = runes.FirstOrDefault(item => item != null && item.RuneId == slot?.runeDefinitionId);
            runeSlots[i].Bind(slot, rune, ShowRune);
        }
        string[] values = PublicProfilePresentation.Sum(loadout.slots).Select(PublicProfilePresentation.Effect).ToArray();
        effectsText.text = values.Length == 0 ? L("profile.noEffects", "No equipped rune bonuses.") : string.Join("\n", values);
        if (loadout.status == "PARTIAL") effectsText.text += "\n" + L("profile.partialEffects", "Available rune data only");
        if (detail != null) ShowRune(loadout.slots?.FirstOrDefault(item => item?.slotIndex == detail.slotIndex));
    }

    void BindHero(string id, int level)
    {
        HeroData hero = heroes.FirstOrDefault(item => item != null && item.HeroId == id);
        heroImage.sprite = hero?.CardImage;
        heroImage.type = Image.Type.Simple;
        heroImage.preserveAspect = true;
        heroImage.enabled = heroImage.sprite != null;
        heroName.text = hero != null && hero.HeroName != hero.HeroId ? hero.HeroName : L("profile.unknownHero", "Unknown hero");
        heroLevel.text = L("profile.heroLevel", "Hero Lv. {0}", level);
        heroRarity.text = hero != null ? PublicProfileLocalization.HeroRank(hero.rank) : "";
        heroRarity.color = hero == null ? Color.white : hero.rank switch {
            HeroData.Rank.Normal => new Color(.48f, .92f, .62f),
            HeroData.Rank.Rare => new Color(.44f, .77f, 1),
            HeroData.Rank.Epic => new Color(.93f, .62f, 1),
            _ => new Color(1, .78f, .34f) };
    }

    bool HasRecordedLoadout()
    {
        BossRecordLoadout record = target?.recordLoadout;
        return record != null && record.schemaVersion == 1 && !string.IsNullOrEmpty(record.heroId)
            && record.heroLevel > 0 && record.heroLevel <= 1000 && record.skills != null && record.skills.Length >= 1 && record.skills.Length <= 5
            && record.skills.All(skill => skill != null && skill.skillId >= 0 && skill.level >= 0 && skill.level <= 20)
            && record.skills.Select(skill => skill.skillId).Distinct().Count() == record.skills.Length;
    }

    void BindRecordLoadout()
    {
        bool available = HasRecordedLoadout();
        if (available) BindHero(target.recordLoadout.heroId, target.recordLoadout.heroLevel);
        else if (target != null && displayed?.loadout?.HasHero != true)
        {
            heroImage.enabled = false;
            heroName.text = "—";
            heroLevel.text = heroRarity.text = string.Empty;
        }
        if (recordCaption != null)
            recordCaption.text = available
                ? L("profile.recordContext", "At this record · {0}", target.score.ToString("N0", ProjectSLocalization.CultureFor()))
                : L("profile.savedHero", "Latest saved hero");
        if (recordStatus != null)
        {
            recordStatus.gameObject.SetActive(!available);
            recordStatus.text = L("profile.recordMissing", "Skill data for this record is unavailable.");
        }
        if (recordSkillGrid != null) recordSkillGrid.gameObject.SetActive(available);
        if (recordSkills == null) return;
        for (int index = 0; index < recordSkills.Length; index++)
        {
            if (recordSkills[index] == null) continue;
            BossRecordSkill skill = available && index < target.recordLoadout.skills.Length ? target.recordLoadout.skills[index] : null;
            SkillDefinitionSO definition = skill != null && skills != null
                ? skills.FirstOrDefault(item => item != null && item.SkillId == skill.skillId) : null;
            recordSkills[index].Bind(skill, definition);
        }
    }

    static BossRankingEntry CopyEntry(BossRankingEntry entry) => new()
    {
        rank = entry.rank, playerId = entry.playerId, displayName = entry.displayName,
        languageCode = entry.languageCode, countryCode = entry.countryCode, profileIconId = entry.profileIconId,
        score = entry.score, seasonId = entry.seasonId, recordId = entry.recordId, recordedAt = entry.recordedAt,
        recordLoadout = BossRecordLoadout.CopyOf(entry.recordLoadout)
    };

    void ShowRune(PublicRuneSlot slot)
    {
        if (slot?.status != "EQUIPPED") { CloseRune(); return; }
        detail = slot;
        RuneData rune = runes.FirstOrDefault(item => item != null && item.RuneId == slot.runeDefinitionId);
        var effects = slot.effects ?? Array.Empty<PublicRuneEffect>();
        runeInfo.RefreshReadOnly(rune, (RuneGrade)slot.grade, rune != null ? rune.RuneName : L("profile.rune", "Rune"),
            string.Join("\n", effects.Select(PublicProfilePresentation.EffectLabel)),
            string.Join("\n", effects.Select(PublicProfilePresentation.EffectValue)));
        runeInfo.gameObject.SetActive(true);
        runeInfo.transform.SetAsLastSibling();
        ApplyFonts();
    }

    void CloseRune()
    {
        detail = null;
        if (runeInfo != null) runeInfo.gameObject.SetActive(false);
    }
}
