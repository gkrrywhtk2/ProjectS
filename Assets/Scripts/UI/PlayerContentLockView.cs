using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Uses the authored boss button's lock artwork. Its existing click handler enforces access.</summary>
public sealed class PlayerContentLockView : MonoBehaviour
{
    [SerializeField] string contentId;
    UserProfileManager profile;
    GameObject lockIcon;
    GameObject caption;

    public string ContentId => contentId;
    public bool IsLocked => !PlayerContentGate.CanAccess(contentId);

    public void Initialize(string id)
    {
        contentId = id;
        CacheVisuals();
        Refresh();
    }

    void OnEnable()
    {
        profile = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (profile != null) profile.ProfileChanged += ProfileChanged;
        if (!string.IsNullOrEmpty(contentId)) { CacheVisuals(); Refresh(); }
    }

    void OnDisable() { if (profile != null) profile.ProfileChanged -= ProfileChanged; }
    void ProfileChanged(UserProfileData _) => Refresh();
    public void Refresh()
    {
        if (string.IsNullOrEmpty(contentId)) return;
        bool locked = IsLocked;
        if (lockIcon != null) lockIcon.SetActive(locked);
        if (caption != null) caption.SetActive(!locked);
    }

    void CacheVisuals()
    {
        if (lockIcon == null) lockIcon = transform.Find("Lock")?.gameObject;
        if (caption == null) caption = transform.Find("Text")?.gameObject;
        if (lockIcon != null && lockIcon.TryGetComponent<Image>(out Image image))
        {
            image.preserveAspect = true;
            image.raycastTarget = false;
        }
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
                // Daily dungeon entry buttons stay unchanged; their common
                // player-level gate is now on the bottom Contents tab.
                if (method != "OpenBossPage") continue;
                PlayerContentLockView view = button.GetComponent<PlayerContentLockView>();
                if (view == null) view = button.gameObject.AddComponent<PlayerContentLockView>();
                view.Initialize(PlayerContentAccess.SeasonBoss);
                break;
            }
        }
    }
}
