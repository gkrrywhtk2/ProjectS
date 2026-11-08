using System.Collections.Generic;
using System.Globalization;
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
    [Header("Season Boss Score")]
    [SerializeField] private GameObject bossScoreRoot;
    [SerializeField] private TMP_Text bossScoreText;
    [SerializeField, Range(1f, 1.4f)] private float bossScorePopScale = 1.2f;
    [SerializeField, Min(0.01f)] private float bossScorePopDuration = 0.22f;

    public GameTimeManager GameClock
    {
        get
        {
            CacheGameClock();
            return gameTimeManager;
        }
    }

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

    bool tutorialHud;
    public void BindTutorial(bool enabled) { tutorialHud = enabled; HideBossTimer(); RefreshAll(); }

    private StageScript currentStage;
    private StageSpawnProfile currentStageProfile;
    private BossRunSession bossRunSession;
    private BossRankingClient bossRankingClient;
    private bool seasonBossHudActive;
    private BossRunPhase lastDisplayedBossPhase;
    private string lastDisplayedSeasonId;
    private long lastDisplayedBossScore = -1;
    private Transform bossScorePopTarget;
    private Vector3 bossScoreRestScale;
    private float bossScorePopElapsed = -1f;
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
        AdvanceBossScorePop(Time.unscaledDeltaTime);
        if (bossTimerActive)
        {
            RefreshBossTimer();
            return;
        }

        RefreshTimerIfNeeded();
    }

    private void OnDisable()
    {
        ResetBossScorePop();
        UnsubscribeHeroLevel();
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
        if (bossScoreRoot != null)
            bossScoreRoot.SetActive(false);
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
        ResetBossScorePop();
        currentStage = stage;
        currentStageProfile = stageProfile;
        bossRunSession = stageProfile != null
            ? FindFirstObjectByType<BossRunSession>(FindObjectsInactive.Include)
            : null;
        bossRankingClient = bossRunSession != null
            ? FindFirstObjectByType<BossRankingClient>(FindObjectsInactive.Include)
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
        BossRunPhase phase = bossRunSession != null ? bossRunSession.Phase : BossRunPhase.Idle;
        string seasonId = bossRunSession != null ? bossRunSession.SeasonId : null;
        if (seasonBossHudActive != IsSeasonBossStage || lastDisplayedBossPhase != phase
            || lastDisplayedSeasonId != seasonId)
        {
            ConfigureBossHud();
            RefreshStageName(true);
        }

        if (!seasonBossHudActive || bossScoreText == null
            || lastDisplayedBossScore == DisplayedBossScore)
            return;

        RefreshBossScore(true);
    }

    private bool IsSeasonBossStage => !tutorialHud && currentStageProfile != null && bossRunSession != null
        && bossRunSession.Content != null && bossRunSession.Content.CombatProfile == currentStageProfile
        && (bossRunSession.Phase == BossRunPhase.Preview || bossRunSession.Phase == BossRunPhase.Preparing
            || bossRunSession.Phase == BossRunPhase.Running || bossRunSession.Phase == BossRunPhase.Finished);

    private long DisplayedBossScore => bossRunSession.Phase == BossRunPhase.Preview
        || bossRunSession.Phase == BossRunPhase.Preparing
        ? 0 : bossRunSession.CurrentScore;

    public void ShowBossTimer(float durationSeconds)
    {
        if (IsSeasonBossStage)
            return;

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
        if (IsSeasonBossStage)
            return;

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

    private void RefreshStageName(bool animateScoreIncrease = false)
    {
        if (bossTimerActive)
        {
            RefreshBossTimer();
            return;
        }

        if (stage_Name == null)
        {
            return;
        }

        stage_Name.text = IsSeasonBossStage ? GetSeasonBossTitle() : GetStageNameText();
        if (IsSeasonBossStage)
            RefreshBossScore(animateScoreIncrease);
    }

    private string GetStageNameText()
    {
        if (tutorialHud) return TutorialText.Get("title");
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

        int totalSeconds = GetDisplayedTimerSeconds();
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

        int totalSeconds = GetDisplayedTimerSeconds();
        if (!force && totalSeconds == lastDisplayedSecond)
        {
            return;
        }

        lastDisplayedSecond = totalSeconds;

        if (game_Timer != null)
            game_Timer.text = GameTimeManager.FormatTime(totalSeconds);
    }

    private int GetDisplayedTimerSeconds()
    {
        if (!IsSeasonBossStage)
            return gameTimeManager != null ? gameTimeManager.ElapsedTotalSeconds : 0;

        float elapsed = gameTimeManager != null ? Mathf.Max(0f, gameTimeManager.ElapsedSeconds) : 0f;
        return Mathf.CeilToInt(Mathf.Max(0f, bossRunSession.Content.DurationSeconds - elapsed));
    }

    private void ConfigureBossHud()
    {
        seasonBossHudActive = IsSeasonBossStage;
        lastDisplayedBossPhase = bossRunSession != null ? bossRunSession.Phase : BossRunPhase.Idle;
        lastDisplayedSeasonId = bossRunSession != null ? bossRunSession.SeasonId : null;
        if (!seasonBossHudActive || bossRunSession.Phase != BossRunPhase.Running)
            ResetBossScorePop();
        FindBossScoreRow();

        if (bossScoreRoot != null)
            bossScoreRoot.SetActive(seasonBossHudActive);
        else if (bossScoreText != null)
            bossScoreText.gameObject.SetActive(seasonBossHudActive);
        Transform legacyScore = transform.Find("SeasonBossScoreRow");
        if (bossScoreRoot != null && legacyScore != null && legacyScore.gameObject != bossScoreRoot)
            legacyScore.gameObject.SetActive(false);
        if (stage_Name != null)
            stage_Name.gameObject.SetActive(true);
        if (game_Timer != null)
            game_Timer.gameObject.SetActive(!bossTimerActive);
    }

    private void FindBossScoreRow()
    {
        if (bossScoreRoot == null && transform.parent != null)
            bossScoreRoot = transform.parent.Find("BossScore")?.gameObject;
        if (bossScoreRoot != null)
        {
            if (bossScoreText == null || !bossScoreText.transform.IsChildOf(bossScoreRoot.transform))
                bossScoreText = bossScoreRoot.GetComponentInChildren<TMP_Text>(true);
            return;
        }
        if (bossScoreText != null)
            return;

        Transform existing = transform.Find("SeasonBossScoreRow");
        if (existing != null)
            bossScoreText = existing.GetComponent<TMP_Text>();
    }

    private void RefreshBossScore(bool animateIncrease = false)
    {
        if (bossScoreText == null || !IsSeasonBossStage)
            return;

        long score = DisplayedBossScore;
        bool increased = lastDisplayedBossScore >= 0 && score > lastDisplayedBossScore;
        if (score < lastDisplayedBossScore)
            ResetBossScorePop();
        lastDisplayedBossScore = score;
        string formattedScore = lastDisplayedBossScore.ToString("N0", ProjectSLocalization.CultureFor());
        bossScoreText.text = bossScoreRoot != null ? formattedScore
            : LocalizationSettings.StringDatabase.GetLocalizedString("Stage", "boss.hud.score", new object[] { formattedScore });
        if (animateIncrease && increased && bossRunSession.Phase == BossRunPhase.Running)
            PlayBossScorePop();
    }

    private void PlayBossScorePop()
    {
        // Coalesce rapid hits into the current pulse; the score still updates every frame.
        // Never capture an animated scale as the next pulse's baseline.
        if (bossScorePopElapsed >= 0f || bossScoreText == null)
            return;
        bossScorePopTarget = bossScoreText.transform;
        bossScoreRestScale = bossScorePopTarget.localScale;
        bossScorePopElapsed = 0f;
    }

    private void AdvanceBossScorePop(float deltaSeconds)
    {
        if (bossScorePopElapsed < 0f)
            return;
        if (bossScorePopTarget == null || !seasonBossHudActive)
        {
            ResetBossScorePop();
            return;
        }

        // Unscaled time lets the text settle even when a hit opens the level-up pause.
        float duration = Mathf.Max(0.01f, bossScorePopDuration);
        bossScorePopElapsed += Mathf.Max(0f, deltaSeconds);
        float progress = bossScorePopElapsed / duration;
        if (progress >= 1f)
        {
            ResetBossScorePop();
            return;
        }
        const float peakAt = 0.2f;
        float pulse = progress < peakAt
            ? 1f - Mathf.Pow(1f - progress / peakAt, 3f)
            : Mathf.Pow(1f - (progress - peakAt) / (1f - peakAt), 3f);
        bossScorePopTarget.localScale = bossScoreRestScale
            * Mathf.Lerp(1f, Mathf.Clamp(bossScorePopScale, 1f, 1.4f), pulse);
    }

    private void ResetBossScorePop()
    {
        if (bossScorePopElapsed >= 0f && bossScorePopTarget != null)
            bossScorePopTarget.localScale = bossScoreRestScale;
        bossScorePopTarget = null;
        bossScorePopElapsed = -1f;
    }

    private string GetSeasonBossTitle()
    {
        string seasonId = bossRunSession.Phase == BossRunPhase.Preview || bossRunSession.Phase == BossRunPhase.Preparing
            ? bossRunSession.SeasonId : bossRunSession.RunSeasonId ?? bossRunSession.SeasonId;
        BossSeasonResponse season = bossRankingClient != null ? bossRankingClient.CurrentSeason : null;
        int number = 0;
        if (season != null && season.seasonId == seasonId && season.sequence > 0)
            number = season.sequence;
        else if (!TryGetSeasonNumber(seasonId, out number))
            TryGetSeasonNumber(bossRunSession.Content.SeasonLabel, out number);
        string formattedNumber = number > 0 ? number.ToString("00", CultureInfo.InvariantCulture) : "--";
        return LocalizationSettings.StringDatabase.GetLocalizedString("Stage", "boss.hud.title",
            new object[] { formattedNumber });
    }

    private static bool TryGetSeasonNumber(string value, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        value = value.TrimEnd();
        int start = value.Length;
        while (start > 0 && value[start - 1] >= '0' && value[start - 1] <= '9')
            start--;
        return start < value.Length && int.TryParse(value.Substring(start), NumberStyles.None,
            CultureInfo.InvariantCulture, out number) && number > 0;
    }

    private void HandleHeroPresentationChanged()
    {
        RefreshHeroLevel();
    }

    private void HandleLocaleChanged(UnityEngine.Localization.Locale locale)
    {
        ResetBossScorePop();
        RefreshBossScore(false);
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

        CacheGameClock();
    }

    private void CacheGameClock()
    {
        if (gameTimeManager == null)
            gameTimeManager = GetComponent<GameTimeManager>();
        if (gameTimeManager == null)
            gameTimeManager = FindFirstObjectByType<GameTimeManager>();
    }
}
