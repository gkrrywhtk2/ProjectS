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

/// <summary>Renders the actual startup login selection without changing its source scene.</summary>
public static class ProjectSAccountSessionNoticeValidation
{
    const string Output = "Logs/AccountSessionNotice";

    [Serializable]
    sealed class Report
    {
        public List<string> errors = new();
        public List<ProjectSKoreanTypographyValidation.Frame> frames = new();
    }

    [MenuItem("Tools/ProjectS/Localization/Validate Account Session Notices")]
    public static void Run()
    {
        Directory.CreateDirectory(Output);
        var report = new Report();
        report.errors.AddRange(ProjectSGlobalTypographyAudit.VerifyPreparedFonts());
        var sourceScene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BackendStartup.unity");
        try
        {
            var gate = sourceScene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<BackendStartupGate>(true)).Single();
            var selection = new SerializedObject(gate).FindProperty("loginSelection").objectReferenceValue as GameObject;
            if (selection == null) throw new InvalidOperationException("The real login selection is missing.");
            LocalizationSettings.InitializationOperation.WaitForCompletion();
            foreach (string locale in new[] { "ko", "en", "ja" })
            foreach (string key in new[] { "system.account.duplicate_session", "system.account.session_ended" })
            foreach (var size in new[] { new Vector2Int(1170, 2532), new Vector2Int(1080, 1920) })
            {
                string name = key.EndsWith("duplicate_session", StringComparison.Ordinal) ? "duplicate" : "ended";
                name += "-" + size.y;
                string expected = ProjectSLocalization.GetForLocale("ButtomUI", key, locale);
                var frame = ProjectSKoreanTypographyValidation.Render(selection, name, locale, "session-notice",
                    size.x, size.y, imageDirectory: Output, bind: copy =>
                    {
                        var label = copy.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == "Text_GuestLogin");
                        label.gameObject.SetActive(true);
                        SystemUiLocalizedLabel.Bind(label, key);
                    }, afterRender: copy =>
                    {
                        var label = copy.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == "Text_GuestLogin");
                        if (label.font == null || !label.font.HasCharacters(expected, out uint[] missing, true, false))
                            report.errors.Add(locale + "/" + key + ": missing prepared glyphs");
                        if (label.text != expected) report.errors.Add(locale + "/" + key + ": wrong localized text");
                    });
                report.frames.Add(frame);
                var status = frame.texts.SingleOrDefault(text => text.path.EndsWith("/Text_GuestLogin", StringComparison.Ordinal));
                if (status == null || !status.rendered || status.overflow || status.truncated || status.boundsOverflow)
                    report.errors.Add(locale + "/" + key + "/" + size.y + ": status is missing, clipped or overflowing");
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(sourceScene);
            File.WriteAllText(Output + "/report.json", JsonUtility.ToJson(report, true));
        }
        if (report.errors.Count > 0) throw new InvalidOperationException(string.Join("\n", report.errors));
        Debug.Log("[AccountSessionNotice] Verified " + report.frames.Count + " original-scene renderings.");
    }

}
#endif
