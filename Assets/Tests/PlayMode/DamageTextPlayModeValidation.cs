#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class DamageTextPlayModeValidation
{
    const string WorldPrefab = "Assets/Prefabs/UI/DamageFont_Root.prefab";
    const string HpPrefab = "Assets/Scripts/UI/BoxDamage/BoxDamageText.prefab";
    const string Captures = "Docs/Performance/DamageTextRefactor/Captures";

    public static IEnumerator Run()
    {
        Assert.That(Application.isPlaying, Is.True);
        var localeFixture = new KoreanTypographyLifecyclePlayModeTests();
        localeFixture.SetUp();
        float previousScale = Time.timeScale;
        var previousRandom = Random.state;
        DamageTextPooling previousPool = DamageTextPooling.instance;
        var instanceField = typeof(DamageTextPooling).GetField("<instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        instanceField.SetValue(null, null);
        GameObject host = null, cameraHost = null, hpCanvasHost = null;
        Scene temporaryScene = default;
        RenderTexture renderTarget = null;
        var previousTarget = RenderTexture.active;
        try
        {
            Time.timeScale = 1;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldPrefab);
            TMP_Text authoredWorld = prefab.GetComponentInChildren<TMP_Text>(true);
            host = new GameObject("Damage presentation validation"); host.SetActive(false);
            var pool = host.AddComponent<DamageTextPooling>(); pool.prefabs = new[] { prefab };
            host.AddComponent<LocalizedFontManager>(); host.SetActive(true);
            Assert.That(DamageTextPooling.instance, Is.SameAs(pool));

            var first = pool.Spawn(0, new Vector3(1, 2, 0), 12, true);
            var other = pool.Spawn(0, Vector3.zero, 34);
            TMP_Text firstValue = first.GetComponent<TMP_Text>();
            Assert.That(firstValue.text, Is.EqualTo("12"));
            Assert.That(firstValue.color.r, Is.EqualTo(1));
            Assert.That(firstValue.color.g, Is.LessThan(.6f));
            first.ReturnToPool(); first.ReturnToPool();
            var reused = pool.Spawn(0, new Vector3(-2, 1, 0), 56);
            Assert.That(reused, Is.SameAs(first));
            Assert.That(reused.GetComponent<TMP_Text>().color, Is.EqualTo(Color.white));
            var concurrent = pool.Spawn(0, Vector3.zero, 78);
            Assert.That(concurrent, Is.Not.SameAs(reused), "A duplicate return must not hand out an active object twice.");
            other.PoolRoot.SetActive(false);
            Assert.That(pool.Spawn(0, Vector3.zero, 90), Is.SameAs(other), "External deactivation must return through the owner queue.");
            first.ReturnToPool(); other.ReturnToPool(); concurrent.ReturnToPool();

            GameObject legacy = pool.Get(0);
            legacy.GetComponentInChildren<DamageText>(true).InitText(123);
            Assert.That(legacy.activeInHierarchy, Is.True);
            legacy.SetActive(false);

            cameraHost = new GameObject("Damage validation camera", typeof(Camera));
            var camera = cameraHost.GetComponent<Camera>();
            camera.orthographic = true; camera.orthographicSize = 5;
            camera.transform.position = new Vector3(0, 0, -20);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .09f, .14f);
            camera.cullingMask = 1 << 31;
            renderTarget = new RenderTexture(1024, 512, 24);
            camera.targetTexture = renderTarget;
            hpCanvasHost = new GameObject("HP damage validation", typeof(RectTransform), typeof(Canvas));
            var canvas = hpCanvasHost.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 10;
            HpDamageText hp = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HpPrefab), hpCanvasHost.transform).GetComponent<HpDamageText>();
            TMP_Text hpValue = hp.GetComponent<TMP_Text>();
            TMP_FontAsset hpFont = hpValue.font; Material hpMaterial = hpValue.fontSharedMaterial;
            Directory.CreateDirectory(Captures);
            foreach (string code in new[] { "ko", "en", "ja", "ko" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                Random.InitState(837);
                DamageText normal = pool.Spawn(0, new Vector3(0, 1.6f, 0), 9999999);
                DamageText critical = pool.Spawn(0, new Vector3(0, -1.3f, 0), 12345, true);
                hp.gameObject.SetActive(true); hp.Play(3.1f, new Vector2(0, -190));
                SetLayer(host.transform); SetLayer(hpCanvasHost.transform);
                yield return null;
                Assert.That(hpValue.text, Is.EqualTo("-4"));
                Assert.That(hpValue.font, Is.SameAs(hpFont)); Assert.That(hpValue.fontSharedMaterial, Is.SameAs(hpMaterial));
                foreach (DamageText value in new[] { normal, critical })
                {
                    TMP_Text text = value.GetComponent<TMP_Text>();
                    Assert.That(text.font, Is.SameAs(authoredWorld.font));
                    Assert.That(text.fontSharedMaterial, Is.SameAs(authoredWorld.fontSharedMaterial));
                    Assert.That(text.GetComponent<UiTextStyle>(), Is.Null);
                    text.ForceMeshUpdate();
                    Assert.That(text.textInfo.characterCount, Is.GreaterThan(0));
                    Assert.That(text.isTextTruncated, Is.False);
                }
                yield return new WaitForSeconds(.08f);
                SaveFrame(camera, renderTarget, Captures + "/damage-" + code + ".png");
                normal.ReturnToPool(); critical.ReturnToPool(); hp.gameObject.SetActive(false);
            }

            var animated = pool.Spawn(0, Vector3.zero, 42);
            int countBeforeReturn = host.transform.childCount;
            yield return new WaitForSeconds(1f);
            Assert.That(animated.PoolRoot.activeSelf, Is.False, "The actual animation event must return the whole prefab root.");
            DamageText afterAnimation = pool.Spawn(0, Vector3.zero, 43);
            Assert.That(host.transform.childCount, Is.EqualTo(countBeforeReturn), "Animation return must make the existing pool reusable.");
            afterAnimation.ReturnToPool();
            var hpAnimated = hp;
            hpAnimated.gameObject.SetActive(true); hpAnimated.Play(1.01f, Vector2.zero);
            yield return new WaitForSeconds(.8f);
            Assert.That(hpAnimated.gameObject.activeSelf, Is.False);
            hpAnimated.gameObject.SetActive(true); hpAnimated.Play(9, Vector2.zero);
            Assert.That(hpValue.color.a, Is.GreaterThan(.9f), "Reused HP damage must restart its fade.");
            hpAnimated.gameObject.SetActive(false);

            DamageText interrupted = pool.Spawn(0, Vector3.zero, 100);
            host.SetActive(false); yield return null; host.SetActive(true);
            Assert.That(interrupted.PoolRoot.activeSelf, Is.False);
            pool.Spawn(0, Vector3.zero, 101).ReturnToPool();

            temporaryScene = SceneManager.CreateScene("Damage pool unload validation");
            SceneManager.MoveGameObjectToScene(host, temporaryScene);
            yield return SceneManager.UnloadSceneAsync(temporaryScene);
            Assert.That(DamageTextPooling.instance == null, Is.True, "A destroyed scene must not keep a pool singleton.");
            host = new GameObject("Replacement damage pool"); host.SetActive(false);
            var replacement = host.AddComponent<DamageTextPooling>(); replacement.prefabs = new[] { prefab }; host.SetActive(true);
            Assert.That(replacement.Spawn(0, Vector3.zero, 102).GetComponent<TMP_Text>().text, Is.EqualTo("102"));
        }
        finally
        {
            RenderTexture.active = previousTarget;
            if (cameraHost != null) Object.DestroyImmediate(cameraHost);
            if (hpCanvasHost != null) Object.DestroyImmediate(hpCanvasHost);
            if (host != null) Object.DestroyImmediate(host);
            if (renderTarget != null) Object.DestroyImmediate(renderTarget);
            if (temporaryScene.IsValid() && temporaryScene.isLoaded) SceneManager.UnloadSceneAsync(temporaryScene);
            instanceField.SetValue(null, previousPool);
            Random.state = previousRandom; Time.timeScale = previousScale;
            localeFixture.TearDown();
        }
    }

    static void SetLayer(Transform root)
    {
        root.gameObject.layer = 31;
        foreach (Transform child in root) SetLayer(child);
    }

    static void SaveFrame(Camera camera, RenderTexture target, string path)
    {
        Canvas.ForceUpdateCanvases(); camera.Render();
        RenderTexture.active = target;
        var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try { frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); frame.Apply(); File.WriteAllBytes(path, frame.EncodeToPNG()); }
        finally { Object.DestroyImmediate(frame); }
    }
}
#endif
