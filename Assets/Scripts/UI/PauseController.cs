using UnityEngine;

public class PauseController : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameRuntimeResetter runtimeResetter;
    [SerializeField] private GameObject pauseRoot;
    [SerializeField] private DamageCheck damageCheck;
    [SerializeField] private bool hidePauseRootOnAwake = true;

    private void Awake()
    {
        CacheReferences();

        if (hidePauseRootOnAwake && pauseRoot != null)
        {
            pauseRoot.SetActive(false);
        }
    }

    public void PauseGameFromButton()
    {
        CacheReferences();

        if (gameStateManager == null || !gameStateManager.IsPlaying)
        {
            return;
        }

        gameStateManager.PauseGame();
        SetPauseRootActive(true);
        damageCheck?.Refresh();
    }

    public void ResumeGameFromButton()
    {
        CacheReferences();

        if (gameStateManager == null || !gameStateManager.IsPaused)
        {
            return;
        }

        gameStateManager.ResumeGame();
        SetPauseRootActive(false);
    }

    public void TogglePauseFromButton()
    {
        CacheReferences();

        if (gameStateManager == null)
        {
            return;
        }

        if (gameStateManager.IsPaused)
        {
            ResumeGameFromButton();
            return;
        }

        PauseGameFromButton();
    }

    public void HidePauseRoot()
    {
        SetPauseRootActive(false);
    }

    public void ReturnToHomeFromConfirm()
    {
        CacheReferences();
        SetPauseRootActive(false);

        if (runtimeResetter != null)
        {
            runtimeResetter.ResetToLobby();
        }
        else
        {
            gameStateManager?.ReadyGame();
        }
    }

    private void SetPauseRootActive(bool isActive)
    {
        if (pauseRoot != null)
        {
            pauseRoot.SetActive(isActive);
        }
    }

    private void CacheReferences()
    {
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (runtimeResetter == null)
        {
            runtimeResetter = FindFirstObjectByType<GameRuntimeResetter>();
        }

        if (damageCheck == null)
        {
            damageCheck = FindFirstObjectByType<DamageCheck>();
        }
    }
}
