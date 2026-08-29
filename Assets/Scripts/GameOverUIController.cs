using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class GameOverUIController : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameRuntimeResetter runtimeResetter;
    [SerializeField] private ResultManager resultManager;
    [SerializeField] private MonsterManager monsterManager;
    [SerializeField] private GameObject gameOverRoot;

    [Header("Daily Dungeon Return")]
    [SerializeField] private GameObject homeBasicRoot;
    [SerializeField, Min(1)] private int dailyDungeonStageNumberStart = 100;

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
            SetGameOverUIActive(gameStateManager.IsGameOver);
        }
    }

    private void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }
    }

    public void ReturnToLobby()
    {
        CacheReferences();
        bool returningFromDailyDungeon = IsCurrentStageDailyDungeon();

        resultManager?.GrantPendingRewards();
        runtimeResetter?.ResetToLobby();

        if (returningFromDailyDungeon)
        {
            SetHomeBasicActive(false);
        }

        SetGameOverUIActive(false);
        gameStateManager?.ReadyGame();
    }

    private void HandleGameStateChanged(GameState state)
    {
        SetGameOverUIActive(state == GameState.GameOver);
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

    private void SetHomeBasicActive(bool isActive)
    {
        if (homeBasicRoot == null)
        {
            return;
        }

        if (homeBasicRoot.activeSelf != isActive)
        {
            homeBasicRoot.SetActive(isActive);
        }
    }

    private bool IsCurrentStageDailyDungeon()
    {
        StageSpawnProfile currentProfile = monsterManager != null ? monsterManager.CurrentSpawnProfile : null;
        return currentProfile != null && currentProfile.StageNumber >= dailyDungeonStageNumberStart;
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
        text.text = "GAME OVER\nTouch to return to lobby";
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 54f;
        text.color = Color.white;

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

        if (monsterManager == null)
        {
            monsterManager = FindFirstObjectByType<MonsterManager>(FindObjectsInactive.Include);
        }

        if (homeBasicRoot == null)
        {
            homeBasicRoot = FindSceneObjectByName("Home_Basic");
        }
    }

    private static GameObject FindSceneObjectByName(string objectName)
    {
        Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
        foreach (Transform targetTransform in transforms)
        {
            if (targetTransform == null)
            {
                continue;
            }

            GameObject targetObject = targetTransform.gameObject;
            if (targetObject.scene.IsValid() && targetObject.name == objectName)
            {
                return targetObject;
            }
        }

        return null;
    }
}
