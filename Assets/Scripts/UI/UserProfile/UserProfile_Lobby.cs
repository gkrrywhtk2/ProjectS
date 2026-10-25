using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UserProfile_Lobby : MonoBehaviour
{
    [SerializeField] private UserProfileManager userProfileManager;
    [SerializeField] private CPManager cpManager;
    [SerializeField] private ProfileIcon profileIconSelector;

    public UserIcon userIcon;
    public TMP_Text userName;
    public TMP_Text userlv;
    public TMP_Text CombatPower;
    [SerializeField] private Image playerExpFill;
    [SerializeField] private TMP_Text playerExpLabel;
    [SerializeField] private TMP_Text nextUnlockLabel;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        CacheReferences();
        SubscribeEvents();
        Refresh();
    }

    void OnDisable()
    {
        UnsubscribeEvents();
    }

    public void Refresh()
    {
        CacheReferences();
        UserProfileData profileData = userProfileManager != null
            ? userProfileManager.EnsureLoaded()
            : null;

        RefreshProfile(profileData);
        RefreshCombatPower();
    }

    void RefreshProfile(UserProfileData profileData)
    {
        SetText(userName, profileData != null ? profileData.userName : "Player");
        SetText(userlv, profileData != null ? Mathf.Max(1, profileData.level).ToString() : "1");
        EnsureProgressDisplay();
        int level = profileData != null ? profileData.level : 1;
        bool isMax = level >= PlayerLevelRules.MaxLevel;
        int required = PlayerLevelRules.GetRequiredExp(level);
        int exp = profileData != null ? profileData.exp : 0;
        if (playerExpFill != null) playerExpFill.fillAmount = isMax ? 1f : Mathf.Clamp01((float)exp / Mathf.Max(1, required));
        SetText(playerExpLabel, isMax ? "MAX" : $"{exp:N0}/{required:N0} EXP");
        string next = PlayerContentAccess.GetNextLockedContent(level, profileData?.unlockedContentIds);
        SetText(nextUnlockLabel, next != null ? PlayerContentGate.L("다음 목표 · ", "NEXT · ", "次の目標 · ")
            + $"Lv.{PlayerContentAccess.GetRequiredLevel(next)} {PlayerContentGate.Name(next)}" : string.Empty);

        if (userIcon == null || profileIconSelector == null)
        {
            return;
        }

        ProfileIconDefinitionSO definition = profileData != null
            ? profileIconSelector.GetDefinitionById(profileData.equippedProfileIconId)
            : null;
        definition ??= profileIconSelector.GetDefaultDefinition();

        userIcon.SetDefinition(definition);
        userIcon.SetState(true, false, false);
    }

    void RefreshCombatPower()
    {
        SetText(
            CombatPower,
            cpManager != null ? cpManager.GetHighestCombatPowerValue().ToString() : "0");
    }

    void SubscribeEvents()
    {
        UnsubscribeEvents();

        if (userProfileManager != null)
        {
            userProfileManager.ProfileChanged += HandleProfileChanged;
        }

        if (cpManager != null)
        {
            cpManager.CombatPowerChanged += HandleCombatPowerChanged;
        }
    }

    void UnsubscribeEvents()
    {
        if (userProfileManager != null)
        {
            userProfileManager.ProfileChanged -= HandleProfileChanged;
        }

        if (cpManager != null)
        {
            cpManager.CombatPowerChanged -= HandleCombatPowerChanged;
        }
    }

    void HandleProfileChanged(UserProfileData profileData)
    {
        RefreshProfile(profileData);
    }

    void HandleCombatPowerChanged()
    {
        RefreshCombatPower();
    }

    void CacheReferences()
    {
        if (userProfileManager == null)
        {
            userProfileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        }

        if (cpManager == null)
        {
            cpManager = FindFirstObjectByType<CPManager>(FindObjectsInactive.Include);
        }

        if (profileIconSelector == null)
        {
            profileIconSelector = FindFirstObjectByType<ProfileIcon>(FindObjectsInactive.Include);
        }
    }

    void EnsureProgressDisplay()
    {
        if (playerExpFill != null || userlv == null || userlv.transform.parent == null) return;
        // The level text lives inside a tiny corner badge; anchor growth to the full profile card.
        Transform parent = transform;
        GameObject track = new("PlayerExpTrack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        track.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)track.transform;
        rect.anchorMin = new Vector2(0, 0); rect.anchorMax = new Vector2(1, 0);
        rect.pivot = new Vector2(0.5f, 1); rect.anchoredPosition = new Vector2(0, -5); rect.sizeDelta = new Vector2(-16, 10);
        track.GetComponent<Image>().color = new Color(0.03f, 0.1f, 0.2f, 0.9f);
        track.GetComponent<Image>().raycastTarget = false;
        GameObject fill = new("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fill.transform.SetParent(track.transform, false);
        playerExpFill = fill.GetComponent<Image>();
        playerExpFill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f);
        playerExpFill.type = Image.Type.Filled; playerExpFill.fillMethod = Image.FillMethod.Horizontal;
        playerExpFill.color = new Color(0.15f, 0.8f, 1); playerExpFill.raycastTarget = false;
        PlayerContentGate.Stretch(playerExpFill.rectTransform);
        playerExpLabel = PlayerContentGate.Text(parent, "PlayerExpLabel", "", 20, TextAlignmentOptions.Center);
        ConfigureProgressLabel(playerExpLabel.rectTransform, -20, 32);
        nextUnlockLabel = PlayerContentGate.Text(parent, "NextContentUnlock", "", 21, TextAlignmentOptions.Center);
        ConfigureProgressLabel(nextUnlockLabel.rectTransform, -52, 48);
    }

    static void ConfigureProgressLabel(RectTransform rect, float y, float height)
    {
        rect.anchorMin = new Vector2(0.5f, 0); rect.anchorMax = new Vector2(0.5f, 0);
        rect.pivot = new Vector2(0.5f, 1); rect.anchoredPosition = new Vector2(0, y); rect.sizeDelta = new Vector2(540, height);
    }

    static void SetText(TMP_Text target, string value)
    {
        if (target != null)
        {
            target.text = value;
        }
    }
}
