#if UNITY_INCLUDE_TESTS
using System.Linq;
using System.IO;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEngine.AddressableAssets;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
#endif

public sealed class KoreanTypographyLifecyclePlayModeTests
{
    GameObject root;
    Locale previous;
#if UNITY_EDITOR
    LocalizationSettings previousSettings;
    ProjectTypographySettings fixtureSettings;
    sealed class ProjectLocales : ILocalesProvider
    {
        public List<Locale> Locales { get; } = new();
        public Locale GetLocale(LocaleIdentifier id) => Locales.FirstOrDefault(l => l.Identifier == id);
        public void AddLocale(Locale locale) => Locales.Add(locale);
        public bool RemoveLocale(Locale locale) => Locales.Remove(locale);
    }
    sealed class ProjectTypographySettings : LocalizationSettings
    {
        AsyncOperationHandle<LocalizationSettings> ready;
        public override AsyncOperationHandle<LocalizationSettings> GetInitializationOperation()
        {
            if (!ready.IsValid()) ready = Addressables.ResourceManager.CreateCompletedOperation<LocalizationSettings>(this, null);
            return ready;
        }
    }
    sealed class ProjectTables : ITableProvider
    {
        public AsyncOperationHandle<T> ProvideTableAsync<T>(string tableName, Locale locale) where T : LocalizationTable
            => Addressables.ResourceManager.CreateCompletedOperation(UnityEditor.AssetDatabase.LoadAssetAtPath<T>(
                "Assets/_Locale/" + (tableName == "Tutorial" ? "Tutorial/" : "Tables/") + tableName + "_" + locale.Identifier.Code + ".asset"), null);
    }
#endif
    [SetUp] public void SetUp()
    {
        if (!Application.isPlaying) Assert.Ignore("Requires real Play Mode callbacks.");
        SetUpForEditorCapture();
    }
    public void SetUpForEditorCapture()
    {
#if UNITY_EDITOR
        // Isolate typography/lifecycle checks from catalog preloading in unrelated startup tests.
        // Locale assets, table contents and runtime localization callbacks remain the real project data.
        previousSettings = LocalizationSettings.Instance;
        fixtureSettings = ScriptableObject.CreateInstance<ProjectTypographySettings>();
        var locales = new ProjectLocales();
        foreach (var language in ProjectSLanguageCatalog.Load().Languages)
            locales.AddLocale(language.Locale);
        fixtureSettings.SetAvailableLocales(locales);
        fixtureSettings.SetStringDatabase(new LocalizedStringDatabase {
            TableProvider = new ProjectTables(), SmartFormatter = ProjectSRegionalPluralFormatter.CreateFormatter() });
        LocalizationSettings.Instance = fixtureSettings;
#endif
        previous = LocalizationSettings.SelectedLocale;
        LocalizationSettings.InitializationOperation.WaitForCompletion();
        Select("ko");
        root = new GameObject("Korean lifecycle", typeof(RectTransform), typeof(Canvas), typeof(LocalizedFontManager));
        ((RectTransform)root.transform).sizeDelta = new Vector2(1170, 2532);
    }
    [TearDown] public void TearDown()
    {
        if (root != null) Object.DestroyImmediate(root);
        LocalizationSettings.SelectedLocale = previous;
#if UNITY_EDITOR
        LocalizationSettings.Instance = previousSettings;
        if (fixtureSettings != null) Object.DestroyImmediate(fixtureSettings);
#endif
    }
    static void Select(string code) => LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);

#if UNITY_EDITOR
    public System.Collections.IEnumerator HeroPurchaseLocaleRoundTrip()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var source = scene.GetRootGameObjects().Single(g => g.name == "UIRoot")
                .transform.Find("Canvas/Hero_Detail").GetComponent<HeroDetail>();
            root.SetActive(false);
            var detail = Object.Instantiate(source, root.transform, false);
            var popup = detail.finalCheckUI;
            // Keep the real popup, purchase button callbacks and localization lifecycle. No account or wallet.
            foreach (var behaviour in detail.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != detail && !(behaviour is UnityEngine.EventSystems.UIBehaviour)
                    && !(behaviour is UiTextStyle) && !(behaviour is UnityEngine.Localization.Components.LocalizeStringEvent))
                    behaviour.enabled = false;
            root.SetActive(true);
            int purchases = 0;
            detail.Open(new HeroDetailViewData { heroId = "hero_hook", hasEnoughPurchaseGem = true,
                purchasePrice = 500, level = 1, progressText = "0/100" }, null, null, _ => purchases++);
            detail.OpenPurchaseFinalCheck();
            var labels = popup.GetComponentsInChildren<UnityEngine.Localization.Components.LocalizeStringEvent>(true);
            Assert.That(labels.Length, Is.EqualTo(4));
            var languages = ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released);
            foreach (string code in languages.Select(l => l.Code).Concat(new[] { "ko" }))
            {
                Select(code);
                yield return null;
                CheckPopup();
                popup.transform.Find("Popup04_TopBar/Button_TermsOfService").GetComponent<Button>().onClick.Invoke();
                Assert.That(popup.activeSelf, Is.False);
                Assert.That(purchases, Is.Zero);
                detail.OpenPurchaseFinalCheck();
                yield return null;
                CheckPopup();

                void CheckPopup()
                {
                    Assert.That(popup.activeInHierarchy, Is.True);
                    foreach (var binding in labels)
                    {
                        var text = binding.GetComponent<TMP_Text>();
                        var reference = binding.StringReference;
                        var entry = LocalizationSettings.StringDatabase.GetTable(reference.TableReference)
                            .GetEntry(reference.TableEntryReference.Key);
                        Assert.That(text.enabled, Is.True, code);
                        Assert.That(text.text, Is.EqualTo(entry.Value), code);
                        Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(text.GetComponent<UiTextStyle>().Role, code)), code);
                    }
                }
            }
            popup.transform.Find("Popup04_TopBar/Button_Confirm").GetComponent<Button>().onClick.Invoke();
            Assert.That(popup.activeSelf, Is.False);
            Assert.That(purchases, Is.EqualTo(1));
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
    }
#endif

    void AddAuthoredLoadingView()
    {
#if UNITY_EDITOR
        Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/StageEntryLoading.prefab"), root.transform);
#endif
    }

    [Test] public void BootstrapStatusUpdatesWhileOpenAndCanReturnToRawServerMessages()
    {
        var text = new GameObject("Bootstrap status", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.transform.SetParent(root.transform, false); text.rectTransform.sizeDelta = new Vector2(900, 200);
        UiTextStyle.SetRole(text, UiTextRole.Body);
        SystemUiLocalizedLabel.Bind(text, "system.loading.server");
        for (int cycle = 0; cycle < 3; cycle++)
            foreach (string code in new[] { "en", "ja", "ko" })
            {
                Select(code);
                Assert.That(text.text, Is.EqualTo(LocalizationSettings.StringDatabase.GetTable(SystemUiCopy.Table).GetEntry("system.loading.server").LocalizedValue));
                Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, code)));
                text.gameObject.SetActive(false); text.gameObject.SetActive(true);
            }
        SystemUiLocalizedLabel.SetRaw(text, "Server-supplied message"); Select("ja");
        Assert.That(text.text, Is.EqualTo("Server-supplied message"));
        SystemUiLocalizedLabel.Bind(text, "system.action.reconnect");
        Assert.That(text.text, Is.EqualTo("再接続"));
    }

    [Test] public void AccountSessionNoticeTracksLocaleReactivationAndCloning()
    {
        var text = new GameObject("Account session notice", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.transform.SetParent(root.transform, false);
        text.rectTransform.sizeDelta = new Vector2(820, 85);
        UiTextStyle.SetRole(text, UiTextRole.Caption).SetAlignment(TextAlignmentOptions.Center);
        var gateObject = new GameObject("Inactive startup gate");
        gateObject.SetActive(false);
        gateObject.transform.SetParent(root.transform, false);
        var gate = gateObject.AddComponent<BackendStartupGate>();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(BackendStartupGate).GetField("loginStatus", flags).SetValue(gate, text);
        var setStatus = typeof(BackendStartupGate).GetMethod("SetLoginStatus", flags);
        foreach (string key in new[] { "system.account.duplicate_session", "system.account.session_ended" })
        {
            setStatus.Invoke(gate, new object[] { key });
            foreach (string code in new[] { "ko", "en", "ja", "ko" })
            {
                Select(code);
                Assert.That(text.text, Is.EqualTo(ProjectSLocalization.GetForLocale(SystemUiCopy.Table, key, code)));
                Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Caption, code)));
                text.gameObject.SetActive(false); text.gameObject.SetActive(true);
                Assert.That(text.text, Is.EqualTo(ProjectSLocalization.GetForLocale(SystemUiCopy.Table, key, code)));
                var clone = Object.Instantiate(text.gameObject, root.transform).GetComponent<TMP_Text>();
                Assert.That(clone.text, Is.EqualTo(text.text));
                Assert.That(clone.font, Is.SameAs(text.font));
                Object.DestroyImmediate(clone.gameObject);
            }
        }
        setStatus.Invoke(gate, new object[] { null });
        Assert.That(text.gameObject.activeSelf, Is.False);
        Assert.That(text.text, Is.Empty);
    }

    [Test] public void OpenShieldMonsterInfoFollowsLocaleChangesAndReopening()
    {
#if UNITY_EDITOR
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/Boss_SD.asset");
        var popupObject = new GameObject("Monster info", typeof(RectTransform));
        popupObject.SetActive(false); popupObject.transform.SetParent(root.transform, false);
        var popup = popupObject.AddComponent<MonsterPopupUI>();
        popup.monsterName = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        popup.monsterName.transform.SetParent(popupObject.transform, false);
        popup.monsterDesc = new GameObject("Description", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        popup.monsterDesc.transform.SetParent(popupObject.transform, false);
        popup.monsterName.rectTransform.sizeDelta = new Vector2(900, 100);
        popup.monsterDesc.rectTransform.sizeDelta = new Vector2(900, 200);
        UiTextStyle.SetRole(popup.monsterName, UiTextRole.SectionTitle);
        UiTextStyle.SetRole(popup.monsterDesc, UiTextRole.Body);
        popup.Open(data);
        for (int cycle = 0; cycle < 2; cycle++)
            foreach (string code in new[] { "en", "ja", "ko" })
            {
                Select(code);
                Assert.That(popup.monsterName.text, Is.EqualTo(code == "ko" ? "실드 에그" : code == "ja" ? "シールドエッグ" : "Shield Egg"));
                Assert.That(popup.monsterDesc.text, Is.EqualTo(LocalizationSettings.StringDatabase.GetLocalizedString("Monster", "monster.shield_egg.description")));
                foreach (var text in new[] { popup.monsterName, popup.monsterDesc })
                {
                    Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(text.GetComponent<UiTextStyle>().Role, code)));
                    text.ForceMeshUpdate(true, true); Assert.That(text.isTextOverflowing, Is.False);
                }
                popupObject.SetActive(false); popup.Open(data);
            }
#endif
    }

    [Test] public void OpenDailyLoginPopupUpdatesAllSevenDaysWhenLocaleChanges()
    {
        var popup = new GameObject("Daily login", typeof(RectTransform));
        popup.SetActive(false); popup.transform.SetParent(root.transform, false);
        var daily = popup.AddComponent<DailyLoginBonus>();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        daily.lists = Enumerable.Range(1, 6).Select(day => {
            var card = new GameObject("Day " + day, typeof(RectTransform), typeof(DailyLoginBonus_List));
            card.transform.SetParent(popup.transform, false);
            var label = new GameObject("Text_Day", typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(card.transform, false);
            return card.GetComponent<DailyLoginBonus_List>();
        }).ToArray();
        var seventh = new GameObject("Day 7", typeof(RectTransform)); seventh.transform.SetParent(popup.transform, false);
        var seventhLabel = new GameObject("Text_Day", typeof(RectTransform), typeof(TextMeshProUGUI)); seventhLabel.transform.SetParent(seventh.transform, false);
        typeof(DailyLoginBonus).GetField("lastDayBonus_Root", flags).SetValue(daily, seventh.transform);
        typeof(DailyLoginBonus).GetField("rewards", flags).SetValue(daily, new DailyLoginBonus.DailyReward[7]);
        var backend = typeof(BackendSession).GetField("state", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var previousBackend = backend.GetValue(null);
        try
        {
            backend.SetValue(null, default(BackendSessionState));
            popup.SetActive(true);
            foreach (string locale in new[] { "ko", "en", "ja", "ko" })
            {
                Select(locale);
                var labels = daily.lists.Select(card => card.transform.Find("Text_Day").GetComponent<TMP_Text>()).Append(seventhLabel.GetComponent<TMP_Text>()).ToArray();
                for (int i = 0; i < labels.Length; i++)
                    Assert.That(labels[i].text, Is.EqualTo(locale == "ko" ? $"{i + 1}일차" : locale == "ja" ? $"{i + 1}日目" : $"DAY {i + 1}"));
            }
            popup.SetActive(false); Select("en"); popup.SetActive(true);
            Assert.That(seventhLabel.GetComponent<TMP_Text>().text, Is.EqualTo("DAY 7"));
        }
        finally { Object.DestroyImmediate(popup); backend.SetValue(null, previousBackend); }
    }

    [Test] public void RepeatedRealProfilePopupsAndSceneEntryKeepKoreanRoles()
    {
        Scene scene = SceneManager.CreateScene("Korean typography destination");
        try
        {
            SceneManager.MoveGameObjectToScene(root, scene);
            for (int i = 0; i < 4; i++)
            {
                var popup = Object.Instantiate(Resources.Load<PlayerPublicProfilePopup>(PlayerPublicProfilePopup.ResourcePath), root.transform);
                popup.gameObject.SetActive(true);
                popup.Render(new PlayerPublicProfileResponse {
                    profile = new PublicPlayerIdentity { displayName = "김승기Player日本語123", countryCode = "KR", playerLevel = 999, profileIconId = "3" },
                    loadout = new PublicPlayerLoadout { status = "READY", selectedHero = new PublicSelectedHero { heroId = "hero_shuri", heroLevel = 99 },
                        slots = Enumerable.Range(0, 6).Select(n => new PublicRuneSlot { slotIndex = n, status = "EMPTY" }).ToArray() }
                });
                foreach (string code in new[] { "ko", "ja", "en", "ko" })
                {
                    Select(code);
                    popup.Close(); popup.gameObject.SetActive(true);
                    root.GetComponent<LocalizedFontManager>().ApplyFonts(popup.transform);
                    foreach (var text in popup.GetComponentsInChildren<TMP_Text>(true))
                    {
                        var style = text.GetComponent<UiTextStyle>();
                        Assert.That(style, Is.Not.Null, text.name);
                        Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(style.Role, code)), text.name);
                    }
                    popup.nameLabel.ForceMeshUpdate(true, true);
                    Assert.That(popup.nameLabel.isTextTruncated, Is.False);
                    if (i == 0) Capture(root.GetComponent<Canvas>(), "profile-runtime-" + code, 390, 844);
                }
                Object.DestroyImmediate(popup.gameObject);
            }
        }
        finally { Object.DestroyImmediate(root); SceneManager.UnloadSceneAsync(scene); }
    }

    [Test] public void RuntimeNumericClonesRestoreAndShareMaterialsAcrossLanguageChanges()
    {
        var source = new GameObject("Generated amount", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        source.transform.SetParent(root.transform, false); source.rectTransform.sizeDelta = new Vector2(650, 100);
        source.font = UiTypographyTheme.Current.english.label; var original = source.font;
        source.fontSize = 40; source.enableAutoSizing = false; source.text = "9,999,999원 100%";
        UiTextStyle.SetRole(source, UiTextRole.Numeric);
        var clone = Object.Instantiate(source, root.transform);
        for (int i = 0; i < 4; i++)
            foreach (string code in new[] { "ja", "en", "ko" })
            {
                Select(code); root.GetComponent<LocalizedFontManager>().ApplyFonts();
                Assert.That(clone.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, code)));
                Assert.That(clone.fontSharedMaterial, Is.SameAs(source.fontSharedMaterial));
                clone.ForceMeshUpdate(true, true);
                Assert.That(clone.isTextTruncated, Is.False);
                if (code == "ko") Assert.That(clone.textInfo.lineCount, Is.EqualTo(1));
            }
    }

    [TestCase("ko"), TestCase("en"), TestCase("ja")] public void AllLocaleLoadingTipsFitTheRealRuntimeView(string code)
    {
        Select(code);
        AddAuthoredLoadingView();
        var loading = StageEntryLoading.Create();
        try
        {
            var tip = loading.transform.Find("TipLoadingScreen/SafeArea/Tip").GetComponent<TMP_Text>();
            var settings = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
            foreach (var item in settings.tips)
            {
                tip.text = item.GetText(code); tip.GetComponent<UiTextStyle>().Apply(code);
                Canvas.ForceUpdateCanvases(); tip.ForceMeshUpdate(true, true);
                Assert.That(tip.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, code)));
                Assert.That(tip.isTextOverflowing, Is.False, item.GetText(code));
                Assert.That(tip.isTextTruncated, Is.False, item.GetText(code));
            }
            tip.text = settings.tips.OrderByDescending(t => t.GetText(code).Length).First().GetText(code);
            loading.transform.Find("TipLoadingScreen").GetComponent<CanvasGroup>().alpha = 1;
            Capture(loading.GetComponent<Canvas>(), "loading-runtime-" + code, 390, 844);
        }
        finally { if (loading != null) Object.DestroyImmediate(loading.gameObject); }
    }

    public System.Collections.IEnumerator DeviceSimulatorKeepsLoadingInsideItsSafeAreaAcrossLocales()
    {
        AddAuthoredLoadingView();
        var loading = StageEntryLoading.Create();
        var measurements = new DeviceMeasurements();
        try
        {
            loading.transform.Find("TipLoadingScreen").GetComponent<CanvasGroup>().alpha = 1;
            foreach (string code in new[] { "ko", "en", "ja" })
            {
                Select(code);
                typeof(StageEntryLoading).GetMethod("RefreshText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(loading, new object[] { code });
                yield return null; yield return null;
                Canvas.ForceUpdateCanvases();
                var safe = (RectTransform)loading.transform.Find("TipLoadingScreen/SafeArea");
                var screen = UnityEngine.Device.Screen.safeArea;
                var expectedMin = new Vector2(screen.xMin / UnityEngine.Device.Screen.width, screen.yMin / UnityEngine.Device.Screen.height);
                var expectedMax = new Vector2(screen.xMax / UnityEngine.Device.Screen.width, screen.yMax / UnityEngine.Device.Screen.height);
                Assert.That(Vector2.Distance(safe.anchorMin, expectedMin), Is.LessThan(.001f));
                Assert.That(Vector2.Distance(safe.anchorMax, expectedMax), Is.LessThan(.001f));
                foreach (var text in loading.GetComponentsInChildren<TMP_Text>())
                {
                    text.ForceMeshUpdate(true, true);
                    Assert.That(text.isTextOverflowing, Is.False, code + ": " + text.text);
                }
                measurements.frames.Add(new DeviceMeasurement { locale = code, width = UnityEngine.Device.Screen.width,
                    height = UnityEngine.Device.Screen.height, safeArea = screen, anchorMin = safe.anchorMin, anchorMax = safe.anchorMax });
                string path = "Docs/TypographyReferences/Implementation/runtime/simulator-" + code + ".png";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (File.Exists(path)) File.Delete(path);
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                Assert.That(shot, Is.Not.Null);
                try { File.WriteAllBytes(path, shot.EncodeToPNG()); }
                finally { Object.DestroyImmediate(shot); }
                Assert.That(File.Exists(path), Is.True, "Unity Game/Simulator screenshot was not written.");
            }
            File.WriteAllText("Docs/TypographyReferences/Implementation/runtime/simulator-measurements.json", JsonUtility.ToJson(measurements, true));
        }
        finally { if (loading != null) Object.DestroyImmediate(loading.gameObject); }
    }
    [System.Serializable] sealed class DeviceMeasurements { public List<DeviceMeasurement> frames = new(); }
    [System.Serializable] sealed class DeviceMeasurement
    {
        public string locale; public int width, height; public Rect safeArea; public Vector2 anchorMin, anchorMax;
    }

    // Render an isolated copy of the real runtime-created hierarchy at a phone's output size.
    static void Capture(Canvas source, string name, int width, int height)
    {
        var canvasObject = new GameObject("Runtime typography capture", typeof(RectTransform), typeof(Canvas));
        var cameraObject = new GameObject("Runtime typography camera", typeof(Camera));
        var target = new RenderTexture(width, height, 24);
        Texture2D picture = null; var previousTarget = RenderTexture.active;
        try
        {
            var canvas = canvasObject.GetComponent<Canvas>(); var camera = cameraObject.GetComponent<Camera>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1170, 2532);
            canvasObject.SetActive(false);
            foreach (Transform child in source.transform) Object.Instantiate(child.gameObject, canvas.transform, false);
            foreach (Transform t in canvas.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 31;
            foreach (var b in canvas.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(b is UnityEngine.EventSystems.UIBehaviour) && !(b is UiTextStyle)) b.enabled = false;
            canvasObject.SetActive(true);
            camera.orthographic = true; camera.orthographicSize = 1266;
            camera.transform.position = new Vector3(0, 0, -100); camera.cullingMask = 1 << 31;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .09f, .14f);
            camera.targetTexture = target; Canvas.ForceUpdateCanvases(); camera.Render();
            RenderTexture.active = target; picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, width, height), 0, 0); picture.Apply();
            const string directory = "Docs/TypographyReferences/Implementation/runtime";
            Directory.CreateDirectory(directory); File.WriteAllBytes(directory + "/" + name + ".png", picture.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previousTarget; Object.DestroyImmediate(canvasObject); Object.DestroyImmediate(cameraObject);
            target.Release(); Object.DestroyImmediate(target); if (picture != null) Object.DestroyImmediate(picture);
        }
    }
}

#endif
