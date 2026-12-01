using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class StageScript : MonoBehaviour
{
    [SerializeField] private int stageId;
    [SerializeField] private string stageName = "Stage";
    [SerializeField] private StageSpawnProfile spawnProfile;
    [SerializeField] private Button leftButton;
    [SerializeField] private Button rightButton;
    [SerializeField] private Button startButton;
    [SerializeField] private Button backButton;
    public StageVisualUI[] stageVisuals;
    public TMP_Text StageNameText;
    [SerializeField] private TMP_Text recommendedCombatPowerText;

    private StageManager stageManager;
    private int stageListIndex = -1;
    private bool buttonsBound;
    private StageSpawnProfile activeStageImageProfile;
    public PlayButtonVisual playButtonVisual;

    public Button RewardEntryButton => startButton;
    public Button PreviousButton => leftButton;
    public Button NextButton => rightButton;
    public int StageId => GetStageId();
    public int StageListIndex => stageListIndex;
    public string StageName => stageName;
    public StageSpawnProfile SpawnProfile => spawnProfile;
    public int StageVisualCount => stageVisuals != null ? stageVisuals.Length : 0;
    public Image StageImage;

    protected virtual void Awake()
    {
        // A disabled copy is used as the boss entry layout. It must not bind
        // stage navigation or update the original stage background.
        if (!enabled)
            return;

        BindButtons();
        ApplyStageImage(GetActiveStageImageProfile());
    }

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        RefreshStageName();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    public void Initialize(StageManager manager, int index)
    {
        stageManager = manager;
        stageListIndex = index;
        BindButtons();
        RefreshStageVisuals();
        RefreshRecommendedCombatPower();
    }

    public void ApplyStageIndex(int index)
    {
        stageListIndex = Mathf.Max(0, index);
        RefreshStageVisuals();
        RefreshRecommendedCombatPower();
    }

    public void ApplyStageProfileVisual(StageSpawnProfile stageProfile)
    {
        activeStageImageProfile = stageProfile != null ? stageProfile : spawnProfile;
        ApplyStageImage(GetActiveStageImageProfile());
    }

    public void Show(bool canMoveLeft, bool canMoveRight)
    {
        Show(canMoveLeft, canMoveRight, true);
    }

    public void Show(bool canMoveLeft, bool canMoveRight, bool canStart)
    {
        gameObject.SetActive(true);
        ApplyStageImage(GetActiveStageImageProfile());
        RefreshStageVisuals();
        RefreshRecommendedCombatPower();
        SetNavigationButtons(canMoveLeft, canMoveRight);
        RefreshStartButton(canStart);
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    public void OnClickPreviousStage()
    {
        if (!TryGetStageManager())
        {
            return;
        }

        stageManager.ShowPreviousStage();
    }

    public void OnClickNextStage()
    {
        if (!TryGetStageManager())
        {
            return;
        }

        stageManager.ShowNextStage();
    }

    public void OnClickStartStage()
    {
        if (!TryGetStageManager())
        {
            OnStartStage();
            return;
        }

        stageManager.OpenLevelSelect(stageListIndex);
    }

    public void OnClickBackToLobby()
    {
        if (!TryGetStageManager())
        {
            Hide();
            return;
        }

        stageManager.BackToLobby();
    }

    public virtual void OnStartStage()
    {
        Debug.Log($"[StageScript] Start Stage {StageId}: {stageName}", this);
    }

    private void BindButtons()
    {
        if (buttonsBound)
        {
            return;
        }

        CacheOptionalButtons();

        if (leftButton != null)
        {
            leftButton.onClick.AddListener(OnClickPreviousStage);
        }

        if (rightButton != null)
        {
            rightButton.onClick.AddListener(OnClickNextStage);
        }

        if (startButton != null)
        {
            startButton.onClick.AddListener(OnClickStartStage);
        }

        if (backButton != null)
        {
            backButton.onClick.AddListener(OnClickBackToLobby);
        }

        buttonsBound = true;
    }

    private void CacheOptionalButtons()
    {
        if (playButtonVisual == null)
        {
            playButtonVisual = GetComponentInChildren<PlayButtonVisual>(true);
        }

        if (backButton != null)
        {
            return;
        }

        Button[] buttons = GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button != null && button.name == "Button_Back")
            {
                backButton = button;
                return;
            }
        }
    }

    private void SetNavigationButtons(bool canMoveLeft, bool canMoveRight)
    {
        if (leftButton != null)
        {
            leftButton.gameObject.SetActive(canMoveLeft);
            leftButton.interactable = canMoveLeft;
        }

        if (rightButton != null)
        {
            rightButton.gameObject.SetActive(canMoveRight);
            rightButton.interactable = canMoveRight;
        }
    }

    private void RefreshStartButton(bool canStart)
    {
        if (playButtonVisual != null)
        {
            playButtonVisual.Refresh(canStart);
        }
    }

    private void RefreshStageVisuals()
    {
        if (stageVisuals == null || stageVisuals.Length == 0)
        {
            return;
        }

        int activeIndex = Mathf.Clamp(stageListIndex, 0, stageVisuals.Length - 1);
        for (int index = 0; index < stageVisuals.Length; index++)
        {
            StageVisualUI stageVisual = stageVisuals[index];
            if (stageVisual != null)
            {
                stageVisual.gameObject.SetActive(index == activeIndex);
            }
        }

        RefreshStageName();
    }

    // Shows the lowest recommended combat power of this stage's levels ("at least this much").
    private void RefreshRecommendedCombatPower()
    {
        if (recommendedCombatPowerText == null || !TryGetStageManager())
        {
            return;
        }

        int stageNumber = StageId;
        string text = "-";
        foreach (StageProfileGroup group in stageManager.ProfileGroups)
        {
            if (group != null && group.StageNumber == stageNumber
                && group.TryGetRecommendedCombatPowerRange(out int min, out _))
            {
                text = min.ToString();
                break;
            }
        }

        recommendedCombatPowerText.text = text;
    }

    private void RefreshStageName()
    {
        if (StageNameText == null)
        {
            return;
        }

        StageVisualUI stageVisual = GetCurrentStageVisual();
        string localizedStageName = stageVisual != null
            ? stageVisual.GetLocalizedStageName(stageName)
            : stageName;
        StageNameText.text = $"{StageId}. {localizedStageName}";
    }

    private void ApplyStageImage(StageSpawnProfile stageProfile)
    {
        if (CombatSessionContext.IsTutorial) return;
        if (StageImage == null || stageProfile == null)
        {
            return;
        }

        StageImage.sprite = stageProfile.StageSprite;
        StageImage.enabled = stageProfile.StageSprite != null;

        RectTransform rectTransform = StageImage.rectTransform;
        rectTransform.offsetMin = new Vector2(rectTransform.offsetMin.x, stageProfile.StageImageBottom);
        rectTransform.offsetMax = new Vector2(rectTransform.offsetMax.x, -stageProfile.StageImageTop);
        rectTransform.localScale = stageProfile.StageImageScale;
    }

    private StageSpawnProfile GetActiveStageImageProfile()
    {
        return activeStageImageProfile != null ? activeStageImageProfile : spawnProfile;
    }

    private StageVisualUI GetCurrentStageVisual()
    {
        if (stageVisuals == null || stageVisuals.Length == 0)
        {
            return null;
        }

        int activeIndex = Mathf.Clamp(stageListIndex, 0, stageVisuals.Length - 1);
        return stageVisuals[activeIndex];
    }

    private void HandleLocaleChanged(UnityEngine.Localization.Locale locale)
    {
        RefreshStageName();
    }

    private bool TryGetStageManager()
    {
        if (stageManager == null)
        {
            stageManager = FindFirstObjectByType<StageManager>();
        }

        if (stageManager != null)
        {
            return true;
        }

        Debug.LogWarning($"[{nameof(StageScript)}] StageManager reference is missing.", this);
        return false;
    }

    private int GetStageId()
    {
        int fallbackStageId = stageListIndex >= 0 ? stageListIndex + 1 : 1;
        if (stageId <= 0)
        {
            return fallbackStageId;
        }

        // Older scene data stored stageId like a zero-based list index.
        if (stageListIndex >= 0 && stageId == stageListIndex)
        {
            return fallbackStageId;
        }

        return stageId;
    }

    private void OnValidate()
    {
        ApplyStageImage(GetActiveStageImageProfile());
    }
}
