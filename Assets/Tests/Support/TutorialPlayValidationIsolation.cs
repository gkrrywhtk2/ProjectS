#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Explicit, Editor-only validation. Production startup and account files are never used.
public static class TutorialPlayValidationIsolation
{
    public const string Flag = "ProjectS.Tutorial.Validation";
    public static string DirectoryPath => Path.GetFullPath("Temp/TutorialValidationAccount");
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Prepare()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        PlayerDataCacheDirectory.ValidationDirectory = DirectoryPath;
        var settings = ProjectSBackendSettings.LoadFromResources();
        SessionState.SetBool(Flag + ".Backend", settings.EnableForInternalTesters);
        Set(settings, "enableForInternalTesters", false);
        typeof(BackendSession).GetMethod("MarkBypassed", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        Directory.CreateDirectory(DirectoryPath);
        foreach (var item in All<CurrencyManager>()) item.SetDataStore(new LocalCurrencyDataStore(DirectoryPath));
        foreach (var item in All<HeroProgressManager>()) item.SetDataStore(new LocalHeroProgressDataStore(DirectoryPath));
        foreach (var item in All<SkillProgressManager>()) item.SetDataStore(new LocalSkillProgressDataStore(DirectoryPath));
        foreach (var item in All<BoxProgressManager>()) item.SetDataStore(new LocalBoxProgressDataStore(DirectoryPath));
        foreach (var item in All<UserProfileManager>()) item.SetDataStore(new LocalUserProfileDataStore(DirectoryPath));
        foreach (var item in All<StageProgressManager>()) item.SetDataStore(new LocalStageProgressDataStore(DirectoryPath));
        foreach (var item in All<RuneManager>()) item.SetDataStores(new LocalRuneEquipDataStore(DirectoryPath), new LocalRuneInventoryDataStore(DirectoryPath));
        foreach (var item in All<DailyQuest_Root>()) Set(item, "stateStore", new QuestStore());
        File.WriteAllText("Logs/Tutorial/isolation.txt", "Offline backend; temporary data stores installed before Awake. Hosts=" + All<MainTutorialHost>().Length);
    }
    static T[] All<T>() where T : UnityEngine.Object => UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
    static void Set(object o, string f, object v) => o.GetType().GetField(f, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(o, v);
    sealed class QuestStore : IDailyQuestStateStore
    {
        DailyQuestStateData data;
        public DailyQuestStateData Load() => data;
        public void Save(DailyQuestStateData value) { data = value; }
    }
}
#endif
