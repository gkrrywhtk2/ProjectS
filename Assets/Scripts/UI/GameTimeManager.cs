using TMPro;
using UnityEngine;

public class GameTimeManager : MonoBehaviour
{
    [SerializeField] private TMP_Text timeText;
    [SerializeField] private GameStateManager gameStateManager;

    private float elapsedSeconds;
    private int lastDisplayedSecond = -1;
    private bool isRunning;

    public float ElapsedSeconds => elapsedSeconds;
    public int ElapsedTotalSeconds => Mathf.FloorToInt(elapsedSeconds);
    public string FormattedElapsedTime => FormatTime(ElapsedTotalSeconds);

    private void Awake()
    {
        CacheReferences();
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
    }

    private void Update()
    {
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

    public void ResetElapsedTime()
    {
        elapsedSeconds = 0f;
        lastDisplayedSecond = -1;
        RefreshTimeText();
    }

    private void HandleGameStateChanged(GameState state)
    {
        isRunning = state == GameState.Playing;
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

        timeText.text = FormatTime(totalSeconds);
    }

    public static string FormatTime(int totalSeconds)
    {
        totalSeconds = Mathf.Max(0, totalSeconds);
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        return $"{minutes:00}:{seconds:00}";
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
