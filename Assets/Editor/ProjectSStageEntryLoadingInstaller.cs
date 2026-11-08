using UnityEditor;

// The old tip prefab remains available for reference and legacy visual tests.
// Re-running the placement menu installs the approved hero transition instead.
public static class ProjectSStageEntryLoadingInstaller
{
    public const string PrefabPath = "Assets/Prefabs/UI/StageEntryLoading.prefab";
    public const string ScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("Tools/ProjectS/UI/Place Stage Entry Loading in Main")]
    public static void Install() => ProjectSHeroLoadingIntegration.InstallMain();
}
