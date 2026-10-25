using System.Globalization;
using TMPro;
using UnityEngine;

public class GameTimeManager : MonoBehaviour
{
    const float MinGameSpeed = 0.01f;

    [SerializeField] private TMP_Text timeText;
    [SerializeField] private GameStateManager gameStateManager;
    [Header("Game Speed")]
    [SerializeField] private float[] gameSpeedSteps = { 1f, 1.5f, 2f };
    [SerializeField, Min(MinGameSpeed)] private float inspectorGameSpeed = 1f;
    [SerializeField] private bool useInspectorGameSpeed;

    private float elapsedSeconds;
    private int lastDisplayedSecond = -1;
    private bool isRunning;
    private int currentGameSpeedIndex;
    private float currentGameSpeed = 1f;
    private float lastAppliedInspectorGameSpeed = -1f;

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
#if UNITY_EDITOR
        if (useInspectorGameSpeed && !Mathf.Approximately(inspectorGameSpeed, lastAppliedInspectorGameSpeed))
        {
            ApplyInspectorGameSpeed();
        }
#endif

        if (!isRunning)
        {
            return;
        }

        elapsedSeconds += Time.deltaTime;
        RefreshTimeText();
    }

    private void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }
    }

    private void OnDestroy()
    {
        Time.timeScale = 1f;
    }

    private void OnValidate()
    {
        inspectorGameSpeed = Mathf.Max(MinGameSpeed, inspectorGameSpeed);

        if (gameSpeedSteps == null)
        {
            return;
        }

        for (int index = 0; index < gameSpeedSteps.Length; index++)
        {
            gameSpeedSteps[index] = Mathf.Max(MinGameSpeed, gameSpeedSteps[index]);
        }
    }

    public void ResetElapsedTime()
    {
        elapsedSeconds = 0f;
        lastDisplayedSecond = -1;
        RefreshTimeText();
    }

    public void CycleGameSpeed()
    {
        if (gameSpeedSteps == null || gameSpeedSteps.Length == 0)
        {
            SetGameSpeed(1f);
            return;
        }

        currentGameSpeedIndex = currentGameSpeedIndex < 0
            ? 0
            : (currentGameSpeedIndex + 1) % gameSpeedSteps.Length;

        SetGameSpeed(GetSpeedStep(currentGameSpeedIndex));
    }

    public void ToggleGameSpeed()
    {
        CycleGameSpeed();
    }

    public void ApplyInspectorGameSpeed()
    {
        SetGameSpeed(inspectorGameSpeed);
    }

    public void ResetGameSpeed()
    {
        SetGameSpeed(GetSpeedStep(0));
    }

    public void SetGameSpeed(float speed)
    {
        currentGameSpeed = Mathf.Max(MinGameSpeed, speed);
        currentGameSpeedIndex = FindSpeedStepIndex(currentGameSpeed);
        lastAppliedInspectorGameSpeed = inspectorGameSpeed;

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

        if (gameStateManager.IsPlaying)
        {
            Time.timeScale = currentGameSpeed;
        }
        else if (gameStateManager.IsPaused || gameStateManager.IsGameOver || gameStateManager.IsClear)
        {
            Time.timeScale = 0f;
        }
        else
        {
            Time.timeScale = 1f;
        }
    }

    private void RefreshGameSpeedButton()
    {
        if (gameSpeedButton == null || gameSpeedButton.value == null)
        {
            return;
        }

        gameSpeedButton.value.text = currentGameSpeed.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private float GetSpeedStep(int index)
    {
        if (gameSpeedSteps == null || gameSpeedSteps.Length == 0)
        {
            return 1f;
        }

        int clampedIndex = Mathf.Clamp(index, 0, gameSpeedSteps.Length - 1);
        return Mathf.Max(MinGameSpeed, gameSpeedSteps[clampedIndex]);
    }

    private int FindSpeedStepIndex(float speed)
    {
        if (gameSpeedSteps == null)
        {
            return -1;
        }

        for (int index = 0; index < gameSpeedSteps.Length; index++)
        {
            if (Mathf.Approximately(speed, gameSpeedSteps[index]))
            {
                return index;
            }
        }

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
