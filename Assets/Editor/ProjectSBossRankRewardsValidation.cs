#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class ProjectSBossRankRewardsValidation
{
    public const string Output = "Logs/BossRankRewardsUI";
    const string Request = "Library/BossRankRewardsUI.request";
    static double nextPoll;
    static ProjectSBossRankRewardsValidation() => EditorApplication.update += Poll;

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating
            || EditorApplication.isPlayingOrWillChangePlaymode) return;
        string mode = File.ReadAllText(Request).Trim(); File.Delete(Request);
        Directory.CreateDirectory(Output);
        try
        {
            if (mode == "install") ProjectSBossRankRewardsInstaller.Install();
            else if (mode == "capture") Capture();
            else if (mode != "inspect") throw new ArgumentException(mode);
            var scene = SceneManager.GetActiveScene();
            var popup = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BossRankRewardPopup>(true)).SingleOrDefault();
            File.WriteAllText(Output + "/" + mode + ".txt", "Completed " + DateTime.UtcNow.ToString("O")
                + "\nScene: " + scene.path + "\nDirty: " + scene.isDirty + "\nRows: " + popup?.rowViews.Count);
        }
        catch (Exception e)
        { File.WriteAllText(Output + "/" + mode + ".error.txt", e.ToString()); Debug.LogException(e); }
    }

    public static void Capture()
    {
        var report = new ProjectSKoreanTypographyValidation.CaptureReport { phase = "boss-rank-rewards" };
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSBossRankRewardsInstaller.PrefabPath);
        var table = AssetDatabase.LoadAssetAtPath<BossRankRewardTable>(ProjectSBossRankRewardsInstaller.TablePath);
        foreach (string locale in new[] { "ko", "en", "ja", "pt-PT", "pt-BR" })
            foreach (int height in new[] { 2532, 2080 })
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(prefab,
                    "BossRankRewards-" + height, locale, "boss-rank-rewards", 1170, height, bind: copy => {
                        ((RectTransform)copy.transform).sizeDelta = new Vector2(1170, height);
                        copy.GetComponent<BossRankRewardPopup>().Initialize(table, null);
                    }, imageDirectory: Output));
        File.WriteAllText(Output + "/captures.json", JsonUtility.ToJson(report, true));
    }
}
#endif
