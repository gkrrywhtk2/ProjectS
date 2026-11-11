using System;
using System.Collections.Generic;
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
    readonly HashSet<int> pauseOwners = new HashSet<int>();
    int nextPauseId;
    IDisposable legacyPause, backgroundPause;

    sealed class PauseLease : IDisposable
    {
        GameStateManager owner;
        readonly int id;
        public PauseLease(GameStateManager owner, int id) { this.owner = owner; this.id = id; }
        public void Dispose() { var target = owner; owner = null; if (target != null) target.ReleasePause(id); }
    }

    public IDisposable AcquirePause()
    {
        int id = ++nextPauseId;
        if (IsGameOver || IsClear) return new PauseLease(this, id);
        if (!IsPaused) stateBeforePause = currentState;
        pauseOwners.Add(id);
        SetState(GameState.Paused);
        return new PauseLease(this, id);
    }

    void ReleasePause(int id)
    {
        if (!pauseOwners.Remove(id)) return;
        if (pauseOwners.Count == 0 && IsPaused) SetState(stateBeforePause);
    }

    public float ResolveTimeScale(float playingSpeed) => IsPlaying
        ? playingSpeed
        : IsPaused || IsGameOver || IsClear || IsReady && CombatSessionContext.IsTutorial ? 0f : 1f;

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
        AudioStateBridge.NotifyOwnerAvailable(gameObject.scene);
    }

    public void SetState(GameState state)
    {
        if (state == GameState.Ready || state == GameState.GameOver || state == GameState.Clear)
        {
            pauseOwners.Clear();
            legacyPause = backgroundPause = null;
            DailyQuest_Root.FlushPendingProgress();
        }
        if (state == GameState.Playing && pauseOwners.Count > 0)
        { stateBeforePause = state; state = GameState.Paused; }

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
        if (legacyPause == null) legacyPause = AcquirePause();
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
        if (legacyPause != null)
        { var pause = legacyPause; legacyPause = null; pause.Dispose(); return; }
        if (pauseOwners.Count > 0 || IsGameOver || IsClear) return;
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
        if (paused && CombatSessionContext.IsTutorial && backgroundPause == null) backgroundPause = AcquirePause();
        else if (!paused) { backgroundPause?.Dispose(); backgroundPause = null; }
    }

    void OnApplicationQuit()
    {
        DailyQuest_Root.FlushPendingProgress();
    }

    void ApplyTimeScale(GameState state)
    {
        Time.timeScale = ResolveTimeScale(GameTimeManager.DefaultGameSpeed);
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
