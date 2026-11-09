#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Runs against the original editor and saved Main; all sample records stay in preview copies.</summary>
[InitializeOnLoad]
public static class ProjectSBossRankingValidation
{
    public const string Output = "Logs/BossRankingUI";
    const string Request = "Library/BossRankingUI.request";
    static double nextPoll;
    static ProjectSBossRankingValidation() => EditorApplication.update += Poll;

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(Request)) return;
        string mode = File.ReadAllText(Request).Trim(); File.Delete(Request);
        Directory.CreateDirectory(Output);
        try
        {
            if (mode == "install") ProjectSBossRankingInstaller.Install();
            else if (mode == "capture") Capture();
            else if (mode != "inspect") throw new ArgumentException(mode);
            var scene = SceneManager.GetActiveScene();
            var ranking = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BossRankingPopup>(true)).FirstOrDefault();
            File.WriteAllText(Output + "/" + mode + ".txt", "Completed " + DateTime.UtcNow.ToString("O")
                + "\nScene: " + scene.path + "\nDirty: " + scene.isDirty
                + "\nRows: " + ranking?.GetComponentsInChildren<BossRankingRecordSkills>(true).Length);
        }
        catch (Exception exception)
        { File.WriteAllText(Output + "/" + mode + ".error.txt", exception.ToString()); Debug.LogException(exception); }
    }

    [MenuItem("Tools/ProjectS/Boss/Capture Ranking Skill Rows")]
    public static void Capture()
    {
        Directory.CreateDirectory(Output);
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var report = new ProjectSKoreanTypographyValidation.CaptureReport { phase = "boss-ranking-skills" };
        try
        {
            var roots = scene.GetRootGameObjects();
            var source = roots.SelectMany(root => root.GetComponentsInChildren<BossRankingPopup>(true)).Single();
            var icons = roots.SelectMany(root => root.GetComponentsInChildren<ProfileIcon>(true)).First();
            foreach (string locale in new[] { "ko", "en", "ja", "pt-PT", "pt-BR" })
                foreach (int height in new[] { 2532, 2080 })
                    report.frames.Add(ProjectSKoreanTypographyValidation.Render(source.gameObject,
                        "BossRanking-" + height, locale, "boss-ranking-skills", 1170, height, bind: copy => {
                            ((RectTransform)copy.transform).sizeDelta = new Vector2(1170, height);
                            BindSamples(copy.GetComponent<BossRankingPopup>(), icons);
                        }, imageDirectory: Output));
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Output + "/captures.json", JsonUtility.ToJson(report, true));
        }
    }

    public static void BindSamples(BossRankingPopup popup, ProfileIcon icons)
    {
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(BossRankingPopup).GetField("iconCatalog", fields).SetValue(popup, icons);
        var bind = typeof(BossRankingPopup).GetMethod("BindRow", fields);
        Transform content = popup.transform.Find("ScrollRect/Viewport/Content");
        foreach (Transform child in content) child.gameObject.SetActive(false);
        var entries = new[] {
            Entry(2, 34828, "Player", 5), Entry(1, 999999999999, "LongNickname_긴이름_日本語", 5),
            Entry(2, 34828, "Player", 5), Entry(3, 450, "Player", 2), Entry(4, 128, "Player", 0) };
        for (int i = 0; i < entries.Length; i++)
        {
            Transform row = content.Find(i == 0 ? "List_Focus" : $"List ({i})");
            row.gameObject.SetActive(true);
            bind.Invoke(popup, new object[] { row, entries[i] });
        }
        Set(popup.transform.Find("Text_Title"), ProjectSLocalization.Runtime("ranking.title"));
        Set(popup.transform.Find("Top_TapMenu/Tap_Focus_Left/Text"), ProjectSLocalization.Runtime("ranking.this_season"));
        Set(popup.transform.Find("Group_Timer/Text (TMP)"), BossSeasonCountdown.Format(86400 * 21 + 36009, 1, ProjectSLocalization.SelectedCode));
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)content);
    }

    public static BossRankingEntry Entry(int rank, long score, string name, int count) => new() {
        rank = rank, playerId = "ranking-ui-fixture-" + rank, displayName = name, profileIconId = "0", score = score,
        recordLoadout = count == 0 ? null : new BossRecordLoadout {
            heroId = "hero_shuri", heroLevel = 7, skills = new[] {
                new BossRecordSkill { skillId = 0, level = 0 }, new BossRecordSkill { skillId = 1, level = 20 },
                new BossRecordSkill { skillId = 3, level = 8 }, new BossRecordSkill { skillId = 6, level = 5 },
                new BossRecordSkill { skillId = 7, level = 1 } }.Take(count).ToArray() } };

    static void Set(Transform target, string value)
    { var text = target?.GetComponent<TMP_Text>(); if (text != null) text.text = value; }
}
#endif
