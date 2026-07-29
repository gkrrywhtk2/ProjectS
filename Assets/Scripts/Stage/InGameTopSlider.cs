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

    [SerializeField] private HeroInGameLevel heroInGameLevel;
    [SerializeField] private GameTimeManager gameTimeManager;

    private StageScript currentStage;
    private StageSpawnProfile currentStageProfile;
    private int lastDisplayedSecond = -1;

    private void Awake()
    {
        CacheReferences();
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
        RefreshTimerIfNeeded();
    }

    private void OnDisable()
    {
        UnsubscribeHeroLevel();
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    public void ApplyStage(StageScript stage)
    {
        ApplyStage(stage, stage != null ? stage.SpawnProfile : null);
    }

    public void ApplyStage(StageScript stage, StageSpawnProfile stageProfile)
    {
        currentStage = stage;
        currentStageProfile = stageProfile;
        RefreshStageName();
    }

    public void Refresh()
    {
        CacheReferences();
        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshStageName();
        RefreshHeroLevel();
        RefreshTimer(true);
    }

    private void RefreshStageName()
    {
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
        if (spawnProfile != null)
        {
            TraitLocalizationEntry stageName = spawnProfile.StageName;
            if (!string.IsNullOrEmpty(stageName.TableKey) && !string.IsNullOrEmpty(stageName.Key))
            {
                return LocalizationSettings.StringDatabase.GetLocalizedString(stageName.TableKey, stageName.Key);
            }
        }

        return currentStage != null ? currentStage.StageName : string.Empty;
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
        int totalSeconds = gameTimeManager != null ? gameTimeManager.ElapsedTotalSeconds : 0;
        if (!force && totalSeconds == lastDisplayedSecond)
        {
            return;
        }

        lastDisplayedSecond = totalSeconds;

        if (game_Timer != null)
        {
            game_Timer.text = GameTimeManager.FormatTime(totalSeconds);
        }
    }

    private void HandleHeroPresentationChanged()
    {
        RefreshHeroLevel();
    }

    private void HandleLocaleChanged(UnityEngine.Localization.Locale locale)
    {
        RefreshStageName();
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
