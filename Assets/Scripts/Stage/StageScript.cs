using UnityEngine;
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

    private StageManager stageManager;
    private int stageListIndex = -1;
    private bool buttonsBound;
    public PlayButtonVisual playButtonVisual;

    public int StageId => GetStageId();
    public int StageListIndex => stageListIndex;
    public string StageName => stageName;
    public StageSpawnProfile SpawnProfile => spawnProfile;

    protected virtual void Awake()
    {
        BindButtons();
    }

    public void Initialize(StageManager manager, int index)
    {
        stageManager = manager;
        stageListIndex = index;
        BindButtons();
    }

    public void Show(bool canMoveLeft, bool canMoveRight)
    {
        Show(canMoveLeft, canMoveRight, true);
    }

    public void Show(bool canMoveLeft, bool canMoveRight, bool canStart)
    {
        gameObject.SetActive(true);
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
}
