using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Readable lock overlays on existing entry buttons; does not replace their listeners.</summary>
public sealed class PlayerContentLockView : MonoBehaviour
{
    [SerializeField] string contentId;
    UserProfileManager profile;
    GameObject overlay;
    TMP_Text requirement;
    float nextRefresh;

    public string ContentId => contentId;
    public bool IsLocked => !PlayerContentGate.CanAccess(contentId);

    public void Initialize(string id)
    {
        contentId = id;
        EnsureOverlay();
        Refresh();
    }

    void OnEnable()
    {
        profile = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (profile != null) profile.ProfileChanged += ProfileChanged;
        if (!string.IsNullOrEmpty(contentId)) { EnsureOverlay(); Refresh(); }
    }

    void OnDisable() { if (profile != null) profile.ProfileChanged -= ProfileChanged; }
    void ProfileChanged(UserProfileData _) => Refresh();
    void Update()
    {
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.5f;
        Refresh();
    }

    public void Refresh()
    {
        if (overlay == null) return;
        overlay.SetActive(IsLocked);
        if (requirement != null) requirement.text = PlayerContentGate.Requirement(contentId);
    }

    void EnsureOverlay()
    {
        if (overlay != null || !(transform is RectTransform)) return;
        overlay = new GameObject("PlayerLevelLock", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        overlay.layer = gameObject.layer;
        overlay.transform.SetParent(transform, false);
        PlayerContentGate.Stretch((RectTransform)overlay.transform);
        Image image = overlay.GetComponent<Image>();
        image.color = new Color(0.035f, 0.055f, 0.12f, 0.88f);
        Button button = overlay.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => PlayerContentGate.ShowLocked(contentId));
        requirement = PlayerContentGate.Text(overlay.transform, "Requirement", PlayerContentGate.Requirement(contentId), 30f, TextAlignmentOptions.Center);
        PlayerContentGate.Stretch(requirement.rectTransform, 12, 12, 8, 8);
        overlay.transform.SetAsLastSibling();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallRuntime()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        InstallInScene();
    }

    static void SceneLoaded(Scene _, LoadSceneMode __) => InstallInScene();

    public static void InstallInScene()
    {
        foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!button.gameObject.scene.IsValid()) continue;
            for (int index = 0; index < button.onClick.GetPersistentEventCount(); index++)
            {
                string method = button.onClick.GetPersistentMethodName(index);
                string id = method == "OpenGoldDungeon" ? PlayerContentAccess.DailyGold
                    : method == "OpenGemDungeon" || method == "OpenDiamondDungeon" ? PlayerContentAccess.DailyGem
                    : method == "OpenBossPage" ? PlayerContentAccess.SeasonBoss : null;
                if (id == null) continue;
                PlayerContentLockView view = button.GetComponent<PlayerContentLockView>();
                if (view == null) view = button.gameObject.AddComponent<PlayerContentLockView>();
                view.Initialize(id);
                break;
            }
        }
    }
}
