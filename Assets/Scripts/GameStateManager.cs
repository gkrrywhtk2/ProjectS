using System;
using UnityEngine;

public enum GameState
{
    Ready = 0,
    Playing = 1,
    Paused = 2,
    GameOver = 3,
    Clear = 4
}

public class GameStateManager : MonoBehaviour
{
    [SerializeField] private GameState currentState = GameState.Ready;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;

    GameState stateBeforePause = GameState.Ready;

    public GameState CurrentState => currentState;
    public bool IsReady => currentState == GameState.Ready;
    public bool IsPlaying => currentState == GameState.Playing;
    public bool IsPaused => currentState == GameState.Paused;
    public bool IsGameOver => currentState == GameState.GameOver;
    public bool IsClear => currentState == GameState.Clear;

    public event Action<GameState> StateChanged;

    void Awake()
    {
        CacheReferences();
        ApplyTimeScale(currentState);
    }

    public void SetState(GameState state)
    {
        if (state == GameState.Ready || state == GameState.GameOver || state == GameState.Clear)
        {
            DailyQuest_Root.FlushPendingProgress();
        }

        if (currentState == state)
        {
            ApplyTimeScale(currentState);
            return;
        }

        currentState = state;
        ApplyTimeScale(currentState);
        StateChanged?.Invoke(currentState);
    }

    public void PauseGame()
    {
        if (currentState != GameState.Paused)
        {
            stateBeforePause = currentState;
        }

        SetState(GameState.Paused);
    }

    public void ReadyGame()
    {
        SetState(GameState.Ready);
    }

    public void StartGame()
    {
        ApplySkillMilestonesForStageStart();
        SetState(GameState.Playing);
    }

    // Boss preparation already applied permanent progress before its starting
    // choices. Reapplying it here would clear effects selected during preparation.
    public void StartPreparedGame()
    {
        SetState(GameState.Playing);
    }

    public void GameOver()
    {
        SetState(GameState.GameOver);
    }

    public void ClearGame()
    {
        SetState(GameState.Clear);
    }

    public void ResumeGame()
    {
        SetState(currentState == GameState.Paused ? stateBeforePause : GameState.Playing);
    }

    void OnDestroy()
    {
        DailyQuest_Root.FlushPendingProgress();
        if (currentState == GameState.Paused || currentState == GameState.GameOver || currentState == GameState.Clear)
        {
            Time.timeScale = 1f;
        }
    }

    void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            DailyQuest_Root.FlushPendingProgress();
        }
    }

    void OnApplicationQuit()
    {
        DailyQuest_Root.FlushPendingProgress();
    }

    static void ApplyTimeScale(GameState state)
    {
        Time.timeScale = state == GameState.Paused || state == GameState.GameOver || state == GameState.Clear ? 0f : 1f;
    }

    void ApplySkillMilestonesForStageStart()
    {
        CacheReferences();

        if (skillManager == null || skillProgressManager == null)
        {
            return;
        }

        skillProgressManager.ApplyUnlockedMilestoneEffects(
            skillManager.GetSkillDefinitions(),
            skillManager);
    }

    void CacheReferences()
    {
        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillProgressManager == null)
        {
            skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        }
    }
}
