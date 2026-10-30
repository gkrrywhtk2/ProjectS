using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Renders copies of the real UI. Never enters Play Mode, grants rewards, or saves Main.</summary>
public static class ProjectSRewardNotificationPreview
{
    [MenuItem("Tools/ProjectS/UI/Preview Reward Notifications")]
    public static void Capture()
    {
        Scene original = SceneManager.GetActiveScene();
        Transform source = original.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas");
        var state = typeof(BackendSession).GetField("state", BindingFlags.NonPublic | BindingFlags.Static);
        object previous = state.GetValue(null);
        var selection = Selection.activeObject;
        Directory.CreateDirectory("Logs/RewardNotifications");
        try
        {
            state.SetValue(null, BackendSessionState.Bypassed);
            Render(source, "lobby", 1170, 2532);
            Render(source, "sizes", 1170, 1300);
            Render(source, "stage", 1170, 2532);
            Render(source, "level", 1170, 2532);
            Render(source, "bounce", 1170, 320);
        }
        finally { state.SetValue(null, previous); Selection.activeObject = selection; }
        Debug.Log("[RewardNotifications] UI previews: Logs/RewardNotifications/lobby.png, sizes.png");
    }

    static void Render(Transform source, string kind, int width, int height)
    {
        Scene original = SceneManager.GetActiveScene();
        Scene preview = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        RenderTexture target = null;
        Texture2D image = null;
        RenderTexture previous = RenderTexture.active;
        Camera camera = null;
        try
        {
            var cameraGo = new GameObject("Preview Camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraGo, preview);
            camera = cameraGo.GetComponent<Camera>(); camera.scene = preview;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.06f, .12f, .22f);
            camera.orthographic = true; camera.orthographicSize = height / 2f;
            camera.transform.position = new Vector3(0, 0, -10);
            target = new RenderTexture(width, height, 24); camera.targetTexture = target;
            var canvasGo = new GameObject("Preview Canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvasGo, preview);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
            if (kind == "lobby")
            {
                Transform home = Clone(source.Find("Home_Basic"), canvas.transform);
                Transform tabs = Clone(source.Find("Tab_01_BottomFlushMenu"), canvas.transform);
                foreach (string path in new[] { "Group_LeftMenu/Button_DailyBonus", "Group_LeftMenu/Button_DailyQuest",
                    "Group_RightMenu/Button_Postbox", "MiddleLayout/Button_Stage" }) Dot(home.Find(path));
                Dot(tabs.Find("Tab_Robby")); Dot(tabs.Find("Tab_Shop"));
                foreach (string path in new[] { "Group_RightMenu/Button_Setting/Alert_Circle_l_Icon_Red",
                    "Group_RightMenu/Button_Setting/Alert_Dot_Red" })
                    if (home.Find(path) != null) home.Find(path).gameObject.SetActive(false);
            }
            else if (kind == "stage" || kind == "level")
            {
                Transform stage = Clone(source.Find("Stages"), canvas.transform);
                Transform levels = stage.Find("SELECT LEVEL");
                levels.gameObject.SetActive(kind == "level");
                var layout = levels.GetComponent<SelectLEVEL>();
                if (kind == "level")
                {
                    foreach (BoxFrame box in layout.boxFrames) if (box != null) { if (box.redDot != null) box.redDot.gameObject.SetActive(false); Dot(box.transform); }
                    Dot(layout.LeftButton.transform); Dot(layout.RightButton.transform);
                }
                else
                {
                    var overview = stage.GetComponent<StageScript>();
                    Dot(overview.RewardEntryButton.transform); Dot(overview.NextButton.transform);
                }
            }
            else if (kind == "bounce")
            {
                float[] times = { 0, .11f, .22f, .43f, .64f, 1.05f };
                for (int i = 0; i < times.Length; i++)
                {
                    Transform item = Clone(source.Find("Home_Basic/Group_LeftMenu/Button_DailyBonus"), canvas.transform);
                    var rect = (RectTransform)item;
                    rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                    rect.sizeDelta = new Vector2(160, 160);
                    rect.anchoredPosition = new Vector2(-480 + i * 192, 20);
                    Dot(item);
                    Transform artwork = item.Find("RewardDot/Artwork");
                    artwork.localScale = Vector3.Scale(artwork.localScale, RewardRedDot.EvaluateEmphasisScale(times[i]));
                    var labelGo = new GameObject("Time", typeof(RectTransform), typeof(TextMeshProUGUI));
                    labelGo.transform.SetParent(canvas.transform, false);
                    var label = labelGo.GetComponent<TMP_Text>();
                    label.text = $"{times[i]:0.00}s";
                    label.fontSize = 26; label.alignment = TextAlignmentOptions.Center;
                    label.rectTransform.sizeDelta = new Vector2(180, 40);
                    label.rectTransform.anchoredPosition = new Vector2(-480 + i * 192, -120);
                }
            }
            else
            {
                string[] paths = { "Home_Basic/Group_LeftMenu/Button_DailyBonus", "Home_Basic/MiddleLayout/Button_Stage",
                    "Stages/commonness/Button_Next", "Tab_01_BottomFlushMenu/Tab_Shop" };
                for (int i = 0; i < paths.Length; i++)
                {
                    Transform item = Clone(source.Find(paths[i]), canvas.transform);
                    var rect = (RectTransform)item; rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                    rect.anchoredPosition = new Vector2(-220, 430 - i * 280);
                    if (paths[i].StartsWith("Tab_")) rect.sizeDelta = new Vector2(234, 200);
                    Dot(item);
                    var labelGo = new GameObject("Size", typeof(RectTransform), typeof(TextMeshProUGUI));
                    labelGo.transform.SetParent(canvas.transform, false);
                    var label = labelGo.GetComponent<TMP_Text>();
                    label.text = $"Parent scale {item.localScale.x:0.##}\n44 × 47.23";
                    label.fontSize = 32; label.alignment = TextAlignmentOptions.Left;
                    var lr = label.rectTransform; lr.sizeDelta = new Vector2(400, 120); lr.anchoredPosition = new Vector2(260, 430 - i * 280);
                }
            }
            Canvas.ForceUpdateCanvases();
            foreach (var dot in canvas.GetComponentsInChildren<RewardRedDot>(true)) dot.UpdateGeometry();
            foreach (TMP_Text text in canvas.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
            File.WriteAllBytes($"Logs/RewardNotifications/{kind}.png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
            EditorSceneManager.CloseScene(preview, true); SceneManager.SetActiveScene(original);
        }
    }

    static Transform Clone(Transform source, Transform parent)
    {
        var clone = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
        foreach (MonoBehaviour component in clone.GetComponentsInChildren<MonoBehaviour>(true))
            if (!(component is UnityEngine.EventSystems.UIBehaviour)) component.enabled = false;
        clone.SetActive(true); return clone.transform;
    }
    static void Dot(Transform parent)
    {
        if (parent == null || !string.IsNullOrEmpty(parent.gameObject.scene.path))
            throw new InvalidOperationException("Preview badges must belong to the temporary scene.");
        foreach (string old in new[] { "Alert_Num", "Alert_Dot_01_Red" })
            if (parent.Find(old) != null) parent.Find(old).gameObject.SetActive(false);
        var go = new GameObject("RewardDot", typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(parent, false); go.GetComponent<LayoutElement>().ignoreLayout = true;
        var view = go.AddComponent<RewardRedDot>();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(RewardRedDot).GetMethod("Build", flags).Invoke(view,
            new object[] { Resources.Load<RewardNotificationSettings>("RewardNotificationSettings").dotPrefab });
        typeof(RewardRedDot).GetField("inset", flags).SetValue(view, RewardNotificationSettings.DotInset);
        typeof(RewardRedDot).GetField("condition", flags).SetValue(view, (Func<bool>)(() => true));
        view.Refresh(false); view.UpdateGeometry();
    }
}
