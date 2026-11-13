#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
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
            else if (mode == "all-final" || mode == "all-stress-final") CaptureReleased(mode);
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

    [Serializable] sealed class FullReport
    {
        public List<ProjectSKoreanTypographyValidation.Frame> frames = new();
        public List<Geometry> geometry = new();
        public List<string> missingGlyphs = new();
    }
    [Serializable] sealed class Geometry
    {
        public string locale;
        public int height;
        public bool titleOutsideHeader, titleOverlapsLeftDecoration, titleOverlapsRightDecoration;
        public List<string> rowErrors = new();
    }

    internal static Rect DrawingIn(TMP_Text text, RectTransform owner, out bool present)
    {
        text.ForceMeshUpdate(true, true);
        present = ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out Bounds ink);
        if (!present) return default;
        Vector3 a = owner.InverseTransformPoint(text.transform.TransformPoint(ink.min));
        Vector3 b = owner.InverseTransformPoint(text.transform.TransformPoint(ink.max));
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    internal static Rect RectIn(RectTransform source, RectTransform owner)
    {
        var corners = new Vector3[4]; source.GetWorldCorners(corners);
        Vector3 a = owner.InverseTransformPoint(corners[0]);
        Vector3 b = owner.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    internal static bool Outside(Rect content, Rect area) => content.xMin < area.xMin - 1 || content.xMax > area.xMax + 1
        || content.yMin < area.yMin - 1 || content.yMax > area.yMax + 1;

    static void CaptureReleased(string phase)
    {
        string directory = "Logs/BossRewardLocalization-2026-11-14/" + phase;
        Directory.CreateDirectory(directory);
        var report = new FullReport();
        var previous = LocalizationSettings.SelectedLocale;
        var fonts = ProjectSAdditionalLanguageCapture.FreezeFontPopulation();
        Scene preview = default;
        BossRankRewardTable stressTable = null;
        string current = "";
        TMP_Text.MissingCharacterEventCallback missing = (unicode, _, __, font, text) => {
            if (text != null && text.GetComponentInParent<BossRankRewardPopup>(true) != null)
                report.missingGlyphs.Add(current + "/" + text.name + "/U+" + unicode.ToString("X4") + "/" + font?.name);
        };
        TMP_Text.OnMissingCharacter += missing;
        try
        {
            preview = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
            var source = preview.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BossRankRewardPopup>(true)).Single();
            var table = AssetDatabase.LoadAssetAtPath<BossRankRewardTable>(ProjectSBossRankRewardsInstaller.TablePath);
            if (phase == "all-stress-final")
            {
                stressTable = UnityEngine.Object.Instantiate(table);
                var tiers = table.Tiers.ToList();
                tiers[0] = new BossRankRewardTier(1, 1, 1, 0, new List<RewardItemStack> {
                    new(table.ItemCatalog.Single(item => item.ItemId == "epic_key"), 1000000),
                    new(table.ItemCatalog.Single(item => item.ItemId == "gem"), 1000000) });
                stressTable.ReplaceImportedData("maximum-server-rewards", tiers);
                table = stressTable;
            }
            foreach (var language in ProjectSLanguageCatalog.Load().Languages.Where(language => language.State == ProjectSLanguageState.Released))
            foreach (int height in new[] { 2532, 2080 })
            {
                current = language.Code + "/" + height;
                var geometry = new Geometry { locale = language.Code, height = height };
                report.geometry.Add(geometry);
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(source.gameObject, "BossRewards-" + height,
                    language.Code, "boss-reward-localization", 1170, height,
                    bind: copy => {
                        ((RectTransform)copy.transform).sizeDelta = new Vector2(1170, height);
                        var popup = copy.GetComponent<BossRankRewardPopup>();
                        if (!popup.Initialize(table, null))
                            throw new InvalidOperationException("Actual reward table failed to bind.");
                    }, imageDirectory: directory, afterRender: copy => {
                        var popup = copy.GetComponent<BossRankRewardPopup>();
                        var top = (RectTransform)copy.transform.Find("Popup04_TopBar/Top");
                        Rect title = DrawingIn(popup.title, top, out bool drawn);
                        geometry.titleOutsideHeader = drawn && Outside(title, top.rect);
                        geometry.titleOverlapsLeftDecoration = drawn && title.Overlaps(RectIn((RectTransform)top.Find("Icon_Deco_Leaf"), top));
                        geometry.titleOverlapsRightDecoration = drawn && title.Overlaps(RectIn((RectTransform)top.Find("Icon_Deco_Right"), top));
                        foreach (var row in popup.rowViews.Where(row => row.gameObject.activeInHierarchy))
                        {
                            var bounds = (RectTransform)row.transform;
                            foreach (var text in new[] { row.rankLabel, row.firstQuantity, row.secondQuantity })
                            {
                                if (text == null || !text.gameObject.activeInHierarchy || string.IsNullOrEmpty(text.text)) continue;
                                Rect ink = DrawingIn(text, bounds, out bool present);
                                if (present && Outside(ink, bounds.rect))
                                    geometry.rowErrors.Add(row.name + "/" + text.name + ": " + text.text);
                                Rect localInk = DrawingIn(text, text.rectTransform, out present);
                                if (present && Outside(localInk, text.rectTransform.rect))
                                    geometry.rowErrors.Add(row.name + "/" + text.name + ": outside text rectangle: " + text.text);
                            }
                            if (row.firstQuantity.gameObject.activeInHierarchy && row.secondQuantity.gameObject.activeInHierarchy)
                            {
                                Rect first = DrawingIn(row.firstQuantity, bounds, out bool firstPresent);
                                Rect second = DrawingIn(row.secondQuantity, bounds, out bool secondPresent);
                                if (firstPresent && secondPresent && first.Overlaps(second))
                                    geometry.rowErrors.Add(row.name + ": reward quantities overlap");
                            }
                        }
                    }));
            }
        }
        finally
        {
            TMP_Text.OnMissingCharacter -= missing;
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
            if (stressTable != null) UnityEngine.Object.DestroyImmediate(stressTable);
            LocalizationSettings.SelectedLocale = previous;
            foreach (var (font, mode) in fonts) if (font != null) font.atlasPopulationMode = mode;
            File.WriteAllText(directory + "/report.json", JsonUtility.ToJson(report, true));
        }
    }
}
#endif
