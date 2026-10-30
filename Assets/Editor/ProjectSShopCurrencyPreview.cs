using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ProjectSShopCurrencyPreview
{
    [MenuItem("Tools/ProjectS/Shop/Preview Currency Products")]
    public static void Capture()
    {
        Scene original = SceneManager.GetActiveScene();
        Transform shop = original.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas/Shop/Scroll View/Viewport/Content");
        var locale = LocalizationSettings.SelectedLocale;
        var selection = Selection.activeObject;
        Directory.CreateDirectory("Logs/ShopCurrency");
        try
        {
            foreach (var sample in new[] { ("ko", "KR"), ("ko", "US"), ("en", "KR"), ("ja", "JP") })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(sample.Item1);
                Render(shop, sample.Item1, sample.Item2);
            }
        }
        finally
        {
            LocalizationSettings.SelectedLocale = locale;
            Selection.activeObject = selection;
        }
        Debug.Log("[ShopCurrency] Preview screenshots saved to Logs/ShopCurrency.");
    }

    static void Render(Transform source, string language, string country)
    {
        Scene original = SceneManager.GetActiveScene();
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
            camera.backgroundColor = new Color(.06f, .12f, .22f);
            camera.orthographic = true; camera.orthographicSize = 950;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.cullingMask = 1 << LayerMask.NameToLayer("UI");
            target = new RenderTexture(1170, 1900, 24); camera.targetTexture = target;
            var canvasObject = new GameObject("Preview Canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvasObject, preview);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1170, 1900);
            foreach (var section in new[] { ("GemPack", 335f), ("GoldPack", -600f) })
            {
                var clone = Object.Instantiate(source.Find(section.Item1).gameObject, canvas.transform);
                var rect = (RectTransform)clone.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2(0, section.Item2);
                foreach (var card in clone.GetComponentsInChildren<ShopCurrencyProductView>(true))
                    card.Refresh(null, ShopMobileStore.Apple, true, country);
            }
            foreach (Transform child in canvasObject.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = LayerMask.NameToLayer("UI");
            Canvas.ForceUpdateCanvases();
            foreach (var text in canvasObject.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            image = new Texture2D(1170, 1900, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1170, 1900), 0, 0); image.Apply();
            File.WriteAllBytes($"Logs/ShopCurrency/{language}-{country}.png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previousTarget;
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (image != null) Object.DestroyImmediate(image);
            EditorSceneManager.CloseScene(preview, true);
            SceneManager.SetActiveScene(original);
        }
    }
}
