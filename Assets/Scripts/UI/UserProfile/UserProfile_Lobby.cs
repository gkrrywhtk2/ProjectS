using TMPro;
using UnityEngine;

public class UserProfile_Lobby : MonoBehaviour
{
    [SerializeField] private UserProfileManager userProfileManager;
    [SerializeField] private CPManager cpManager;
    [SerializeField] private ProfileIcon profileIconSelector;

    public UserIcon userIcon;
    public TMP_Text userName;
    public TMP_Text userlv;
    public TMP_Text CombatPower;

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

    static void SetText(TMP_Text target, string value)
    {
        if (target != null)
        {
            target.text = value;
        }
    }
}
