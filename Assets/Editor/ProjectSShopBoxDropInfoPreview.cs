using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ProjectSShopBoxDropInfoPreview
{
    [MenuItem("Tools/ProjectS/UI/Preview Shop Box Drop Info")]
    public static void Capture()
    {
        var source = SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(x => x.GetComponentsInChildren<ShopBoxDropInfoPopup>(true)).Single();
        var previousLocale = LocalizationSettings.SelectedLocale;
        var previousSelection = Selection.activeObject;
        Directory.CreateDirectory("Logs/ShopBoxDropInfo");
        try
        {
            foreach (string locale in new[] { "ko", "en", "ja" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
                Capture(source, locale + "-normal", false, 1170, 2532);
                if (locale == "ko")
                {
                    Capture(source, "ko-epic", true, 1170, 2532);
                    Capture(source, "ko-short", false, 1080, 1920);
                    Capture(source, "ko-tablet", false, 1536, 2048);
                    Capture(source, "ko-detail", false, 1170, 1450);
                    Capture(source, "ko-scrolled", false, 1170, 1450, true);
                }
            }
        }
        finally
        {
            LocalizationSettings.SelectedLocale = previousLocale;
            Selection.activeObject = previousSelection;
        }
        Debug.Log("[ShopBoxDropInfo] Captured previews in Logs/ShopBoxDropInfo.");
    }

    static void Capture(ShopBoxDropInfoPopup source, string name, bool epic, int width, int height, bool scrolled = false)
    {
        Scene originalScene = SceneManager.GetActiveScene();
        Scene preview = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        RenderTexture target = null;
        Texture2D image = null;
        Camera camera = null;
        var previousTarget = RenderTexture.active;
        try
        {
            var cameraObject = new GameObject("Preview Camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, preview);
            camera = cameraObject.GetComponent<Camera>();
            camera.scene = preview;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .25f, .5f);
            camera.orthographic = true;
            camera.orthographicSize = 1170f * height / width / 2f;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.cullingMask = 1 << LayerMask.NameToLayer("UI");
            target = new RenderTexture(width, height, 24);
            camera.targetTexture = target;
            var canvasObject = new GameObject("Preview Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.layer = LayerMask.NameToLayer("UI");
            SceneManager.MoveGameObjectToScene(canvasObject, preview);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var canvasRect = (RectTransform)canvas.transform;
            canvasRect.sizeDelta = new Vector2(1170, 1170f * height / width);
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1170, 2532);
            scaler.matchWidthOrHeight = 0;
            var clone = Object.Instantiate(source, canvas.transform);
            if (epic) clone.OpenEpic(); else clone.OpenNormal();
            Canvas.ForceUpdateCanvases();
            clone.Refresh();
            LayoutRebuilder.ForceRebuildLayoutImmediate(clone.scrollRect.content);
            foreach (var text in clone.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            if (scrolled)
            {
                clone.scrollRect.Rebuild(CanvasUpdate.PostLayout);
                clone.scrollRect.verticalNormalizedPosition = 0;
                clone.scrollRect.Rebuild(CanvasUpdate.PostLayout);
                Canvas.ForceUpdateCanvases();
            }
            camera.Render();
            RenderTexture.active = target;
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            File.WriteAllBytes("Logs/ShopBoxDropInfo/" + name + ".png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previousTarget;
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (image != null) Object.DestroyImmediate(image);
            EditorSceneManager.CloseScene(preview, true);
            SceneManager.SetActiveScene(originalScene);
        }
    }
}
