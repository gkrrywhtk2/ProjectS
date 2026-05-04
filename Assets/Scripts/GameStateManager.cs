using System;
using UnityEngine;

public enum GameState
{
    Ready = 0,
    Playing = 1,
    Paused = 2,
    GameOver = 3
}

public class GameStateManager : MonoBehaviour
{
    [SerializeField] private GameState currentState = GameState.Ready;

    GameState stateBeforePause = GameState.Ready;

    public GameState CurrentState => currentState;
    public bool IsReady => currentState == GameState.Ready;
    public bool IsPlaying => currentState == GameState.Playing;
    public bool IsPaused => currentState == GameState.Paused;
    public bool IsGameOver => currentState == GameState.GameOver;

    public event Action<GameState> StateChanged;

    void Awake()
    {
        ApplyTimeScale(currentState);
    }

    public void SetState(GameState state)
    {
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
        SetState(GameState.Playing);
    }

    public void GameOver()
    {
        SetState(GameState.GameOver);
    }

    public void ResumeGame()
    {
        SetState(currentState == GameState.Paused ? stateBeforePause : GameState.Playing);
    }

    void OnDestroy()
    {
        if (currentState == GameState.Paused || currentState == GameState.GameOver)
        {
            Time.timeScale = 1f;
        }
    }

    static void ApplyTimeScale(GameState state)
    {
        Time.timeScale = state == GameState.Paused || state == GameState.GameOver ? 0f : 1f;
    }
}
