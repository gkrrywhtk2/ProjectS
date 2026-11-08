using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class GameOverUIController : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameRuntimeResetter runtimeResetter;
    [SerializeField] private ResultManager resultManager;
    [SerializeField] private GameObject gameOverRoot;
    [SerializeField] private HeroLoadingTransition loadingTransition;

    bool isReturningToLobby;

    private void Awake()
    {
        CacheReferences();
        EnsureGameOverRoot();
        if (gameOverRoot != null)
        {
            SetGameOverUIActive(false);
        }
    }

    private void OnEnable()
    {
        CacheReferences();
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged += HandleGameStateChanged;
            HandleGameStateChanged(gameStateManager.CurrentState);
        }
    }

    private void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }
    }

    public async void ReturnToLobby() => await ReturnToLobbyAsync();
    public async void ReturnToLobbyWithoutResult() => await ReturnToLobbyAsync(false);

    public async System.Threading.Tasks.Task ReturnToLobbyAsync(bool requireResultPersistence = true)
    {
        if (isReturningToLobby)
        {
            return;
        }

        isReturningToLobby = true;
        CacheReferences();

        HeroLoadingTransition.Session loading = null;
        try
        {
            using var backendOverlay = PlayLoading.SuppressBackendRequestOverlay();
            if (Application.isPlaying)
            {
                if (loadingTransition == null)
                    throw new System.InvalidOperationException("The lobby return loading transition is not bound.");
                loading = loadingTransition.Begin(destroyCancellationToken);
                await loading.WaitForCoverAsync();
            }
            if (requireResultPersistence && resultManager != null && !await resultManager.EnsureStageEndPersistenceAsync()) return;
            loading?.ThrowIfCancelled();
            if (this == null) return;
            if (requireResultPersistence) resultManager?.GrantPendingRewards();
            runtimeResetter?.ResetToLobby();
            SetGameOverUIActive(false);
            gameStateManager?.ReadyGame();
            await PlayLoading.WaitUntilHiddenAsync(destroyCancellationToken);
            if (loading != null) await loading.CompleteAsync();
        }
        catch (System.OperationCanceledException) { }
        catch (System.Exception error) { Debug.LogWarning("[Stage] Lobby return failed: " + error.Message, this); }
        finally { loading?.Dispose(); isReturningToLobby = false; }
    }

    private void HandleGameStateChanged(GameState state)
    {
        if (CombatSessionContext.IsTutorial) { SetGameOverUIActive(false); return; }
        if (state == GameState.GameOver)
        {
            if (resultManager != null)
            {
                SetGameOverUIActive(false);
                resultManager.ShowSurvivalDefeatResult();
                return;
            }

            SetGameOverUIActive(true);
            return;
        }

        SetGameOverUIActive(false);
    }

    private void SetGameOverUIActive(bool isActive)
    {
        if (gameOverRoot == null)
        {
            return;
        }

        if (gameOverRoot.activeSelf != isActive)
        {
            gameOverRoot.SetActive(isActive);
        }
    }

    private void EnsureGameOverRoot()
    {
        if (gameOverRoot != null)
        {
            return;
        }

        GameObject canvasObject = new("GameOver_UI", typeof(RectTransform));
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        canvasObject.AddComponent<CanvasScaler>();
        canvasObject.AddComponent<GraphicRaycaster>();

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.anchorMin = Vector2.zero;
        canvasRect.anchorMax = Vector2.one;
        canvasRect.offsetMin = Vector2.zero;
        canvasRect.offsetMax = Vector2.zero;

        Image dimImage = canvasObject.AddComponent<Image>();
        dimImage.color = new Color(0f, 0f, 0f, 0.7f);

        GameObject textObject = new("Text_GameOver");
        textObject.transform.SetParent(canvasObject.transform, false);

        RectTransform textRect = textObject.AddComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0f, 0f);
        textRect.anchorMax = new Vector2(1f, 1f);
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        TMP_Text text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = ProjectSLocalization.Runtime("result.game_over");
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 54f;
        text.color = Color.white;
        textRect.anchorMin = new Vector2(0f, 0.5f);
        textRect.anchorMax = new Vector2(1f, 0.7f);
        UiTextStyle.SetRole(text, UiTextRole.Title);

        TMP_Text description = PlayerContentGate.Text(canvasObject.transform, "Description",
            ProjectSLocalization.Runtime("result.return_lobby_hint"),
            36f, TextAlignmentOptions.Center);
        description.rectTransform.anchorMin = new Vector2(0f, 0.3f);
        description.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        description.rectTransform.offsetMin = description.rectTransform.offsetMax = Vector2.zero;

        gameOverRoot = canvasObject;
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

        if (resultManager == null)
        {
            resultManager = FindFirstObjectByType<ResultManager>(FindObjectsInactive.Include);
        }
    }
}
