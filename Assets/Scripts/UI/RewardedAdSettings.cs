using UnityEngine;

[CreateAssetMenu(fileName = "RewardedAdSettings", menuName = "ProjectS/Ads/Rewarded Ad Settings")]
public sealed class RewardedAdSettings : ScriptableObject
{
    const string ResourcePath = "RewardedAdSettings";
    static RewardedAdSettings cachedSettings;
    static bool loadAttempted;

    [Header("Shared rewarded ad unit IDs")]
    [SerializeField] string iosAdUnitId;
    [SerializeField] string androidAdUnitId;

    public string ActiveAdUnitId
    {
        get
        {
#if UNITY_IOS
            return GetAdUnitId(isIos: true);
#else
            return GetAdUnitId(isIos: false);
#endif
        }
    }

    public string GetAdUnitId(bool isIos) => isIos ? iosAdUnitId : androidAdUnitId;

    public static RewardedAdSettings Load()
    {
        if (!loadAttempted)
        {
            cachedSettings = Resources.Load<RewardedAdSettings>(ResourcePath);
            loadAttempted = true;
        }
        return cachedSettings;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache()
    {
        cachedSettings = null;
        loadAttempted = false;
    }
}
