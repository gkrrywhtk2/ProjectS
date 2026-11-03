using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class GameOverUIController : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameRuntimeResetter runtimeResetter;
    [SerializeField] private ResultManager resultManager;
    [SerializeField] private GameObject gameOverRoot;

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

    public async void ReturnToLobby()
    {
        if (isReturningToLobby)
        {
            return;
        }

        isReturningToLobby = true;
        CacheReferences();

        if (resultManager != null && !await resultManager.EnsureStageEndPersistenceAsync())
        {
            isReturningToLobby = false;
            return;
        }

        resultManager?.GrantPendingRewards();
        runtimeResetter?.ResetToLobby();

        SetGameOverUIActive(false);
        gameStateManager?.ReadyGame();
        isReturningToLobby = false;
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
        text.text = PlayerContentGate.L("게임 종료", "GAME OVER", "ゲームオーバー");
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 54f;
        text.color = Color.white;
        textRect.anchorMin = new Vector2(0f, 0.5f);
        textRect.anchorMax = new Vector2(1f, 0.7f);
        UiTextStyle.SetRole(text, UiTextRole.Title);

        TMP_Text description = PlayerContentGate.Text(canvasObject.transform, "Description",
            PlayerContentGate.L("탭하면 로비로 돌아갑니다", "Touch to return to lobby", "タップしてロビーに戻る"),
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
