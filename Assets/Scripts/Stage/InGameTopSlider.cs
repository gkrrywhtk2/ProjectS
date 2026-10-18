using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class InGameTopSlider : MonoBehaviour
{
    public TMP_Text stage_Name;
    public TMP_Text lv;
    public TMP_Text game_Timer;
    public Slider exp_Slider;
    public Slider bossTime_Slider;

    [SerializeField] private HeroInGameLevel heroInGameLevel;
    [SerializeField] private GameTimeManager gameTimeManager;

    [Header("Local Boss Combat HUD")]
    [SerializeField] private Sprite bossHudBackgroundSprite;
    [SerializeField] private Sprite bossHudBorderSprite;

    [Header("Boss Timer Presentation")]
    [SerializeField] private Image bossTimeFillImage;
    [SerializeField] private TMP_Text bossTimeRemainingText;
    [SerializeField] private Color bossTimeSafeColor = new(1f, 0.78f, 0f, 1f);
    [SerializeField] private Color bossTimeWarningColor = new(1f, 0.42f, 0.05f, 1f);
    [SerializeField] private Color bossTimeDangerColor = new(1f, 0.08f, 0.06f, 1f);
    [SerializeField, Range(0f, 1f)] private float bossTimeWarningThreshold = 0.5f;
    [SerializeField, Range(0f, 1f)] private float bossTimeDangerThreshold = 0.2f;
    [SerializeField, Min(0f)] private float bossTimerIntroSeconds = 0.35f;
    [SerializeField, Min(0.1f)] private float bossTimerFillCatchUpSpeed = 12f;
    [SerializeField, Min(0f)] private float bossTimerDangerPulseSpeed = 8f;
    [SerializeField, Range(0f, 1f)] private float bossTimerDangerPulseMinAlpha = 0.45f;

    private StageScript currentStage;
    private StageSpawnProfile currentStageProfile;
    private BossRunSession bossRunSession;
    private RectTransform bossHudRoot;
    private TMP_Text bossDamageValue;
    private TMP_Text bossTimeValue;
    private long lastDisplayedBossScore = -1;
    private int lastDisplayedSecond = -1;
    private bool bossTimerActive;
    private float bossTimerDurationSeconds = 1f;
    private float bossTimerRemainingSeconds;
    private float bossTimerIntroElapsedSeconds;
    private float bossTimerVisualFill01 = 1f;
    private bool bossTimerModeApplied;
    private bool hasAppliedBossTimerMode;
    private Color bossTimeFillOriginalColor;
    private bool hasBossTimeFillOriginalColor;
    private readonly List<GameObject> hiddenBossTimeDecorations = new();

    private void Awake()
    {
        CacheReferences();
        SetBossTimerMode(false);
        RefreshAll();
    }

    private void OnEnable()
    {
        CacheReferences();
        SubscribeHeroLevel();
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        RefreshAll();
    }

    private void Update()
    {
        RefreshBossScoreIfNeeded();
        if (bossTimerActive)
        {
            RefreshBossTimer();
            return;
        }

        RefreshTimerIfNeeded();
    }

    private void OnDisable()
    {
        UnsubscribeHeroLevel();
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    private void OnValidate()
    {
        bossTimerFillCatchUpSpeed = Mathf.Max(0.1f, bossTimerFillCatchUpSpeed);
        bossTimerDangerPulseMinAlpha = Mathf.Clamp01(bossTimerDangerPulseMinAlpha);
        bossTimeDangerThreshold = Mathf.Clamp01(bossTimeDangerThreshold);
        bossTimeWarningThreshold = Mathf.Clamp01(bossTimeWarningThreshold);
    }

    public void ApplyStage(StageScript stage)
    {
        ApplyStage(stage, stage != null ? stage.SpawnProfile : null);
    }

    public void ApplyStage(StageScript stage, StageSpawnProfile stageProfile)
    {
        currentStage = stage;
        currentStageProfile = stageProfile;
        bossRunSession = stageProfile != null && stageProfile.LocalOnlyResult
            ? FindFirstObjectByType<BossRunSession>(FindObjectsInactive.Include)
            : null;
        lastDisplayedBossScore = -1;
        lastDisplayedSecond = -1;
        HideBossTimer();
        ConfigureBossHud();
        RefreshStageName();
        RefreshTimer(true);
    }

    private void RefreshBossScoreIfNeeded()
    {
        if (currentStageProfile == null || !currentStageProfile.LocalOnlyResult
            || bossRunSession == null || bossDamageValue == null
            || lastDisplayedBossScore == bossRunSession.CurrentScore)
            return;

        lastDisplayedBossScore = bossRunSession.CurrentScore;
        RefreshStageName();
    }

    public void ShowBossTimer(float durationSeconds)
    {
        bossTimerDurationSeconds = Mathf.Max(0.01f, durationSeconds);
        bossTimerRemainingSeconds = bossTimerDurationSeconds;
        bossTimerIntroElapsedSeconds = 0f;
        bossTimerVisualFill01 = 1f;
        bossTimerActive = true;
        SetBossTimerMode(true);
        RefreshBossTimer();
    }

    public void UpdateBossTimer(float remainingSeconds, float durationSeconds)
    {
        bossTimerDurationSeconds = Mathf.Max(0.01f, durationSeconds);
        bossTimerRemainingSeconds = Mathf.Clamp(remainingSeconds, 0f, bossTimerDurationSeconds);
        bossTimerActive = true;
        SetBossTimerMode(true);
        RefreshBossTimer();
    }

    public void HideBossTimer()
    {
        if (!bossTimerActive)
        {
            SetBossTimerMode(false);
            ConfigureBossHud();
            return;
        }

        bossTimerActive = false;
        bossTimerRemainingSeconds = 0f;
        bossTimerIntroElapsedSeconds = 0f;
        bossTimerVisualFill01 = 1f;
        SetBossTimerMode(false);
        ConfigureBossHud();
        RefreshStageName();
        RefreshHeroLevel();
        RefreshTimer(true);
    }

    public void Refresh()
    {
        CacheReferences();
        RefreshAll();
    }

    private void RefreshAll()
    {
        if (bossTimerActive)
        {
            RefreshBossTimer();
            return;
        }

        SetBossTimerMode(false);
        ConfigureBossHud();
        RefreshStageName();
        RefreshHeroLevel();
        RefreshTimer(true);
    }

    private void RefreshStageName()
    {
        if (bossTimerActive)
        {
            RefreshBossTimer();
            return;
        }

        if (currentStageProfile != null && currentStageProfile.LocalOnlyResult)
        {
            if (bossDamageValue != null)
                bossDamageValue.text = $"{bossRunSession?.CurrentScore ?? 0:N0}";
            return;
        }

        if (stage_Name == null)
        {
            return;
        }

        stage_Name.text = GetStageNameText();
    }

    private string GetStageNameText()
    {
        StageSpawnProfile spawnProfile = currentStageProfile != null
            ? currentStageProfile
            : currentStage != null ? currentStage.SpawnProfile : null;

        int stageLevel = spawnProfile != null ? spawnProfile.StageLevel : 0;
        string stageNameText = string.Empty;
        if (spawnProfile != null)
        {
            TraitLocalizationEntry stageName = spawnProfile.StageName;
            if (!string.IsNullOrEmpty(stageName.TableKey) && !string.IsNullOrEmpty(stageName.Key))
            {
                stageNameText = LocalizationSettings.StringDatabase.GetLocalizedString(stageName.TableKey, stageName.Key);
            }
        }

        if (string.IsNullOrEmpty(stageNameText) && currentStage != null)
        {
            stageNameText = currentStage.StageName;
        }

        return stageLevel > 0 ? $"{stageNameText} Lv{stageLevel}" : stageNameText;
    }

    private void RefreshHeroLevel()
    {
        CacheReferences();

        if (heroInGameLevel == null)
        {
            if (lv != null)
            {
                lv.text = "0/20";
            }

            if (exp_Slider != null)
            {
                exp_Slider.minValue = 0f;
                exp_Slider.maxValue = 1f;
                exp_Slider.value = 0f;
            }

            return;
        }

        if (lv != null)
        {
            lv.text = GetHeroLevelText();
        }

        if (exp_Slider != null)
        {
            exp_Slider.minValue = 0f;
            exp_Slider.maxValue = 1f;
            exp_Slider.value = heroInGameLevel.ExpProgress01;
        }
    }

    private string GetHeroLevelText()
    {
        bool isMaxLevel = heroInGameLevel.CurrentDisplayLevel >= heroInGameLevel.MaxDisplayLevelValue;
        return isMaxLevel
            ? "MAX"
            : $"{heroInGameLevel.CurrentDisplayLevel}/{heroInGameLevel.MaxDisplayLevelValue}";
    }

    private void RefreshTimerIfNeeded()
    {
        if (bossTimerActive)
        {
            RefreshBossTimer();
            return;
        }

        CacheReferences();

        int totalSeconds = gameTimeManager != null ? gameTimeManager.ElapsedTotalSeconds : 0;
        if (totalSeconds == lastDisplayedSecond)
        {
            return;
        }

        RefreshTimer(false);
    }

    private void RefreshTimer(bool force)
    {
        if (bossTimerActive)
        {
            RefreshBossTimer();
            return;
        }

        int totalSeconds = gameTimeManager != null ? gameTimeManager.ElapsedTotalSeconds : 0;
        if (!force && totalSeconds == lastDisplayedSecond)
        {
            return;
        }

        lastDisplayedSecond = totalSeconds;

        if (currentStageProfile != null && currentStageProfile.LocalOnlyResult)
        {
            float remaining = Mathf.Max(0f, currentStageProfile.TargetDurationSeconds
                - (gameTimeManager != null ? gameTimeManager.ElapsedSeconds : 0f));
            if (bossTimeValue != null)
            {
                bossTimeValue.text = GameTimeManager.FormatTime(Mathf.CeilToInt(remaining));
                bossTimeValue.color = GetBossTimerPresentationColor(
                    remaining / Mathf.Max(1f, currentStageProfile.TargetDurationSeconds));
            }
            return;
        }

        if (game_Timer != null)
            game_Timer.text = GameTimeManager.FormatTime(totalSeconds);
    }

    private void ConfigureBossHud()
    {
        bool isLocalBoss = currentStageProfile != null && currentStageProfile.LocalOnlyResult;
        if (isLocalBoss)
            EnsureBossHud();

        bool showBossHud = isLocalBoss && bossHudRoot != null;
        if (bossHudRoot != null)
            bossHudRoot.gameObject.SetActive(showBossHud);
        if (stage_Name != null)
            stage_Name.gameObject.SetActive(!showBossHud);
        if (game_Timer != null)
            game_Timer.gameObject.SetActive(!showBossHud && !bossTimerActive);
    }

    private void EnsureBossHud()
    {
        if (bossHudRoot != null || stage_Name == null || game_Timer == null)
            return;

        GameObject root = new("BossCombatHUD", typeof(RectTransform));
        bossHudRoot = root.GetComponent<RectTransform>();
        bossHudRoot.SetParent(transform, false);
        bossHudRoot.anchorMin = new Vector2(0.08f, 1f);
        bossHudRoot.anchorMax = new Vector2(0.92f, 1f);
        bossHudRoot.pivot = new Vector2(0.5f, 0f);
        bossHudRoot.anchoredPosition = new Vector2(0f, 12f);
        bossHudRoot.sizeDelta = new Vector2(0f, 104f);
        bossHudRoot.SetAsLastSibling();

        RectTransform damagePanel = CreateBossHudPanel("DamagePanel", 0f, 0.64f, 0f, -10f);
        RectTransform timePanel = CreateBossHudPanel("TimePanel", 0.64f, 1f, 10f, 0f);
        CreateBossHudText(stage_Name, damagePanel, "DamageLabel", "BOSS DAMAGE", 30f, false, true);
        bossDamageValue = CreateBossHudText(stage_Name, damagePanel,
            "DamageValue", "0", 52f, true, false);
        CreateBossHudText(stage_Name, timePanel, "TimeLabel", "TIME LEFT", 30f, false, true);
        bossTimeValue = CreateBossHudText(game_Timer, timePanel,
            "TimeValue", "05:00", 52f, true, false);
    }

    private RectTransform CreateBossHudPanel(
        string objectName, float anchorLeft, float anchorRight, float insetLeft, float insetRight)
    {
        GameObject panel = new(objectName, typeof(RectTransform), typeof(Image));
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.SetParent(bossHudRoot, false);
        rect.anchorMin = new Vector2(anchorLeft, 0f);
        rect.anchorMax = new Vector2(anchorRight, 1f);
        rect.offsetMin = new Vector2(insetLeft, 0f);
        rect.offsetMax = new Vector2(insetRight, 0f);

        Image background = panel.GetComponent<Image>();
        background.sprite = bossHudBackgroundSprite;
        background.type = bossHudBackgroundSprite != null ? Image.Type.Sliced : Image.Type.Simple;
        background.color = new Color(0.18f, 0.12f, 0.29f, 0.94f);
        background.raycastTarget = false;

        if (bossHudBorderSprite != null)
        {
            GameObject border = new("Border", typeof(RectTransform), typeof(Image));
            RectTransform borderRect = border.GetComponent<RectTransform>();
            borderRect.SetParent(rect, false);
            borderRect.anchorMin = Vector2.zero;
            borderRect.anchorMax = Vector2.one;
            borderRect.offsetMin = Vector2.zero;
            borderRect.offsetMax = Vector2.zero;
            Image borderImage = border.GetComponent<Image>();
            borderImage.sprite = bossHudBorderSprite;
            borderImage.type = Image.Type.Sliced;
            borderImage.color = new Color(1f, 0.74f, 0.31f, 0.95f);
            borderImage.raycastTarget = false;
        }

        return rect;
    }

    private static TMP_Text CreateBossHudText(
        TMP_Text template, RectTransform parent, string objectName, string value,
        float fontSize, bool isValue, bool useGold)
    {
        TMP_Text label = Instantiate(template, parent, false);
        label.gameObject.name = objectName;
        label.gameObject.SetActive(true);
        label.text = value;
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontSize;
        label.enableAutoSizing = isValue;
        label.fontSizeMin = isValue ? 32f : fontSize;
        label.fontSizeMax = fontSize;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Truncate;
        label.color = useGold
            ? new Color(1f, 0.81f, 0.44f, 1f)
            : Color.white;
        label.raycastTarget = false;

        RectTransform rect = label.rectTransform;
        rect.anchorMin = isValue ? new Vector2(0f, 0f) : new Vector2(0f, 1f);
        rect.anchorMax = isValue ? new Vector2(1f, 0f) : new Vector2(1f, 1f);
        rect.pivot = isValue ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 1f);
        rect.anchoredPosition = isValue ? new Vector2(0f, 8f) : new Vector2(0f, -7f);
        rect.sizeDelta = isValue ? new Vector2(-24f, 56f) : new Vector2(-24f, 36f);
        return label;
    }

    private void HandleHeroPresentationChanged()
    {
        RefreshHeroLevel();
    }

    private void HandleLocaleChanged(UnityEngine.Localization.Locale locale)
    {
        if (bossTimerActive)
        {
            return;
        }

        RefreshStageName();
    }

    private void RefreshBossTimer()
    {
        SetBossTimerMode(true);
        float remainingRatio = Mathf.Clamp01(bossTimerRemainingSeconds / bossTimerDurationSeconds);
        float displayRatio = GetBossTimerDisplayRatio(remainingRatio);
        Color presentationColor = GetBossTimerPresentationColor(remainingRatio);
        float pulseAlpha = GetBossTimerPulseAlpha(remainingRatio);
        Color pulsedColor = presentationColor;
        pulsedColor.a *= pulseAlpha;

        if (bossTime_Slider != null)
        {
            bossTime_Slider.minValue = 0f;
            bossTime_Slider.maxValue = 1f;
            bossTime_Slider.value = displayRatio;
        }

        if (bossTimeFillImage != null)
        {
            bossTimeFillImage.color = pulsedColor;
        }

        if (bossTimeRemainingText != null)
        {
            bossTimeRemainingText.text = FormatBossTimeRemaining(bossTimerRemainingSeconds);
            bossTimeRemainingText.color = Color.white;
        }
    }

    private static string FormatBossTimeRemaining(float remainingSeconds)
    {
        int totalCentiseconds = Mathf.Max(0, Mathf.CeilToInt(remainingSeconds * 100f));
        int seconds = totalCentiseconds / 100;
        int centiseconds = totalCentiseconds % 100;
        return $"{seconds:00}:{centiseconds:00}";
    }

    private void SetBossTimerMode(bool active)
    {
        if (hasAppliedBossTimerMode && bossTimerModeApplied == active)
        {
            return;
        }

        hasAppliedBossTimerMode = true;
        bossTimerModeApplied = active;
        if (bossTime_Slider != null && bossTime_Slider.gameObject.activeSelf != active)
        {
            bossTime_Slider.gameObject.SetActive(active);
        }

        bool showNormalTimer = !active;
        if (exp_Slider != null && exp_Slider.gameObject.activeSelf != showNormalTimer)
        {
            exp_Slider.gameObject.SetActive(showNormalTimer);
        }

        if (game_Timer != null && game_Timer.gameObject.activeSelf != showNormalTimer)
        {
            game_Timer.gameObject.SetActive(showNormalTimer);
        }

        if (active)
        {
            CacheBossTimerPresentationReferences();
            if (bossTimeRemainingText != null)
            {
                bossTimeRemainingText.gameObject.SetActive(true);
            }

            HideBossTimePositiveDecorations();
            return;
        }

        RestoreBossTimerColors();
        if (bossTimeRemainingText != null)
        {
            bossTimeRemainingText.gameObject.SetActive(false);
        }
    }

    private float GetBossTimerDisplayRatio(float remainingRatio)
    {
        if (bossTimerIntroSeconds > 0f && bossTimerIntroElapsedSeconds < bossTimerIntroSeconds)
        {
            bossTimerIntroElapsedSeconds += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(bossTimerIntroElapsedSeconds / bossTimerIntroSeconds);
            float easedProgress = 1f - (1f - progress) * (1f - progress);
            bossTimerVisualFill01 = Mathf.Lerp(1f, remainingRatio, easedProgress);
            return bossTimerVisualFill01;
        }

        float catchUp = 1f - Mathf.Exp(-bossTimerFillCatchUpSpeed * Time.unscaledDeltaTime);
        bossTimerVisualFill01 = Mathf.Lerp(bossTimerVisualFill01, remainingRatio, catchUp);
        if (Mathf.Abs(bossTimerVisualFill01 - remainingRatio) <= 0.001f)
        {
            bossTimerVisualFill01 = remainingRatio;
        }

        return bossTimerVisualFill01;
    }

    private Color GetBossTimerPresentationColor(float remainingRatio)
    {
        float warningThreshold = Mathf.Clamp01(bossTimeWarningThreshold);
        float dangerThreshold = Mathf.Min(Mathf.Clamp01(bossTimeDangerThreshold), warningThreshold);

        if (remainingRatio <= dangerThreshold)
        {
            return bossTimeDangerColor;
        }

        if (remainingRatio <= warningThreshold)
        {
            float t = Mathf.InverseLerp(dangerThreshold, warningThreshold, remainingRatio);
            return Color.Lerp(bossTimeDangerColor, bossTimeWarningColor, t);
        }

        float safeT = Mathf.InverseLerp(warningThreshold, 1f, remainingRatio);
        return Color.Lerp(bossTimeWarningColor, bossTimeSafeColor, safeT);
    }

    private float GetBossTimerPulseAlpha(float remainingRatio)
    {
        if (remainingRatio > Mathf.Clamp01(bossTimeDangerThreshold) || bossTimerDangerPulseSpeed <= 0f)
        {
            return 1f;
        }

        float pulse01 = (Mathf.Sin(Time.unscaledTime * bossTimerDangerPulseSpeed) + 1f) * 0.5f;
        return Mathf.Lerp(bossTimerDangerPulseMinAlpha, 1f, pulse01);
    }

    private void CacheBossTimerPresentationReferences()
    {
        if (bossTime_Slider == null)
        {
            return;
        }

        if (bossTimeFillImage == null && bossTime_Slider.fillRect != null)
        {
            bossTimeFillImage = bossTime_Slider.fillRect.GetComponent<Image>();
        }

        if (bossTimeFillImage != null && !hasBossTimeFillOriginalColor)
        {
            bossTimeFillOriginalColor = bossTimeFillImage.color;
            hasBossTimeFillOriginalColor = true;
        }
    }

    private void RestoreBossTimerColors()
    {
        if (bossTimeFillImage != null && hasBossTimeFillOriginalColor)
        {
            bossTimeFillImage.color = bossTimeFillOriginalColor;
        }
    }

    private void HideBossTimePositiveDecorations()
    {
        if (bossTime_Slider == null)
        {
            return;
        }

        if (bossTime_Slider.handleRect != null)
        {
            bossTime_Slider.handleRect.gameObject.SetActive(false);
        }

        Transform[] children = bossTime_Slider.GetComponentsInChildren<Transform>(true);
        for (int index = 0; index < children.Length; index++)
        {
            Transform child = children[index];
            if (child == null || child == bossTime_Slider.transform)
            {
                continue;
            }

            string childName = child.name.ToLowerInvariant();
            if (!childName.Contains("star") && !childName.Contains("spark") && !childName.Contains("particle"))
            {
                continue;
            }

            if (child.gameObject.activeSelf)
            {
                hiddenBossTimeDecorations.Add(child.gameObject);
                child.gameObject.SetActive(false);
            }
        }
    }

    private void SubscribeHeroLevel()
    {
        if (heroInGameLevel != null)
        {
            heroInGameLevel.PresentationChanged -= HandleHeroPresentationChanged;
            heroInGameLevel.PresentationChanged += HandleHeroPresentationChanged;
        }
    }

    private void UnsubscribeHeroLevel()
    {
        if (heroInGameLevel != null)
        {
            heroInGameLevel.PresentationChanged -= HandleHeroPresentationChanged;
        }
    }

    private void CacheReferences()
    {
        if (heroInGameLevel == null)
        {
            heroInGameLevel = FindFirstObjectByType<HeroInGameLevel>();
            SubscribeHeroLevel();
        }

        if (gameTimeManager == null)
        {
            gameTimeManager = FindFirstObjectByType<GameTimeManager>();
        }
    }
}
