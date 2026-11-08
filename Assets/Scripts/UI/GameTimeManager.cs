using System.Globalization;
using TMPro;
using UnityEngine;

public class GameTimeManager : MonoBehaviour
{
    public const float DefaultGameSpeed = 1.5f;
    static readonly float[] GameSpeedSteps = { 1.5f, 2f, 2.5f };

    [SerializeField] private TMP_Text timeText;
    [SerializeField] private GameStateManager gameStateManager;
#if UNITY_EDITOR
    [Header("Editor Testing")]
    [Tooltip("Add x10 after x2.5 when cycling the speed button in the Editor only.")]
    [SerializeField] private bool enableEditor10xSpeed;
#endif
    bool Editor10xEnabled
    {
        get
        {
#if UNITY_EDITOR
            return enableEditor10xSpeed;
#else
            return false;
#endif
        }
    }
    int SpeedStepCount => GameSpeedSteps.Length + (Editor10xEnabled ? 1 : 0);

    private float elapsedSeconds;
    private int lastDisplayedSecond = -1;
    private bool isRunning;
    private int currentGameSpeedIndex;
    private float currentGameSpeed = DefaultGameSpeed;

    public GameSpeedButton gameSpeedButton;

    public float ElapsedSeconds => elapsedSeconds;
    public int ElapsedTotalSeconds => Mathf.FloorToInt(elapsedSeconds);
    public string FormattedElapsedTime => FormatTime(ElapsedTotalSeconds);
    public float CurrentGameSpeed => currentGameSpeed;

    private void Awake()
    {
        CacheReferences();
        SetGameSpeed(GetSpeedStep(0));
        ResetElapsedTime();
    }

    private void OnEnable()
    {
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        CacheReferences();

        if (gameStateManager != null)
        {
            gameStateManager.StateChanged += HandleGameStateChanged;
            isRunning = gameStateManager.IsPlaying;
        }

        ApplyTimeScaleForCurrentState();
        RefreshGameSpeedButton();
    }

    private void Update()
    {
        // Disabling the Editor option at x10 returns to the highest normal speed.
        if (!Editor10xEnabled && currentGameSpeed > GameSpeedSteps[GameSpeedSteps.Length - 1])
            SetGameSpeed(GameSpeedSteps[GameSpeedSteps.Length - 1]);

        if (!isRunning)
        {
            return;
        }

        elapsedSeconds += Time.deltaTime;
        RefreshTimeText();
    }

    private void OnDisable()
    {
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }
    }

    private void OnDestroy()
    {
        Time.timeScale = 1f;
    }

    public void ResetElapsedTime()
    {
        elapsedSeconds = 0f;
        lastDisplayedSecond = -1;
        RefreshTimeText();
    }

    public void CycleGameSpeed()
    {
        currentGameSpeedIndex = currentGameSpeedIndex < 0
            ? 0
            : (currentGameSpeedIndex + 1) % SpeedStepCount;

        SetGameSpeed(GetSpeedStep(currentGameSpeedIndex));
    }

    public void ToggleGameSpeed()
    {
        CycleGameSpeed();
    }

    public void ResetGameSpeed()
    {
        SetGameSpeed(GetSpeedStep(0));
    }

    public void SetGameSpeed(float speed)
    {
        currentGameSpeed = float.IsNaN(speed) || float.IsInfinity(speed) ? DefaultGameSpeed
            : Mathf.Clamp(speed, DefaultGameSpeed, Editor10xEnabled ? 10f : GameSpeedSteps[GameSpeedSteps.Length - 1]);
        currentGameSpeedIndex = FindSpeedStepIndex(currentGameSpeed);

        ApplyTimeScaleForCurrentState();
        RefreshGameSpeedButton();
    }

    private void HandleGameStateChanged(GameState state)
    {
        isRunning = state == GameState.Playing;
        ApplyTimeScaleForCurrentState();
    }

    private void RefreshTimeText()
    {
        if (timeText == null)
        {
            return;
        }

        int totalSeconds = Mathf.FloorToInt(elapsedSeconds);
        if (totalSeconds == lastDisplayedSecond)
        {
            return;
        }

        lastDisplayedSecond = totalSeconds;

        // A HUD can present elapsed time or a mode-specific countdown. Give
        // that component sole ownership of its label to avoid Update-order races.
        InGameTopSlider hud = timeText.GetComponentInParent<InGameTopSlider>(true);
        if (hud != null && hud.isActiveAndEnabled && hud.game_Timer == timeText)
            return;

        timeText.text = FormatTime(totalSeconds);
    }

    public static string FormatTime(int totalSeconds)
    {
        totalSeconds = Mathf.Max(0, totalSeconds);
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        return $"{minutes:00}:{seconds:00}";
    }

    private void ApplyTimeScaleForCurrentState()
    {
        if (gameStateManager == null)
        {
            Time.timeScale = currentGameSpeed;
            return;
        }

        Time.timeScale = gameStateManager.ResolveTimeScale(currentGameSpeed);
    }

    private void RefreshGameSpeedButton()
    {
        if (gameSpeedButton == null || gameSpeedButton.value == null)
        {
            return;
        }

        gameSpeedButton.value.text = "x " + currentGameSpeed.ToString("0.#", ProjectSLocalization.CultureFor());
    }

    void HandleLocaleChanged(UnityEngine.Localization.Locale _) => RefreshGameSpeedButton();

    private float GetSpeedStep(int index) => Editor10xEnabled && index == GameSpeedSteps.Length
        ? 10f : GameSpeedSteps[Mathf.Clamp(index, 0, GameSpeedSteps.Length - 1)];

    private int FindSpeedStepIndex(float speed)
    {
        for (int index = 0; index < SpeedStepCount; index++)
            if (Mathf.Approximately(speed, GetSpeedStep(index))) return index;
        return -1;
    }

    private void CacheReferences()
    {
        if (timeText == null)
        {
            timeText = GetComponentInChildren<TMP_Text>(true);
        }

        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }
}
