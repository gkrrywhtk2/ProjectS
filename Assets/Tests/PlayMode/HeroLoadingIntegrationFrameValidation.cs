#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class HeroLoadingIntegrationFrameValidation
{
    const string Output = "Logs/HeroLoadingIntegration";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
    static T Get<T>(object owner, string field) => (T)owner.GetType().GetField(field, Hidden).GetValue(owner);
    static IEnumerator Until(Func<bool> done, float timeout = 12f)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + timeout;
        while (!done() && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        Assert.That(done(), Is.True, "The real-frame operation timed out.");
    }
    static IEnumerator Seconds(float seconds)
    {
        double end = Time.realtimeSinceStartupAsDouble + seconds;
        while (Time.realtimeSinceStartupAsDouble < end) yield return null;
    }
    static IEnumerator Capture(string name, bool expectOpaqueCover = false)
    {
        Directory.CreateDirectory(Output);
        yield return new WaitForEndOfFrame();
        var picture = ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            File.WriteAllBytes(Output + "/" + name + ".png", picture.EncodeToPNG());
            if (expectOpaqueCover)
                Assert.That(picture.GetPixel(picture.width / 4, picture.height / 4).b, Is.GreaterThan(.4f),
                    "The opaque blue cover must actually render above a concealed title.");
        }
        finally { Object.DestroyImmediate(picture); }
        yield return null;
    }

    sealed class Fixture : IDisposable
    {
        readonly List<Object> objects = new();
        readonly float scale = Time.timeScale;
        readonly bool hadMemory = PlayerPrefs.HasKey(LoadingHeroMemory.PreferenceKey);
        readonly string memory = LoadingHeroMemory.LastHeroId;
        readonly FieldInfo backend = typeof(BackendSession).GetField("state", BindingFlags.Static | BindingFlags.NonPublic);
        readonly object previousBackend;
        public Camera Backdrop { get; }
        public Fixture()
        {
            previousBackend = backend.GetValue(null);
            backend.SetValue(null, BackendSessionState.Bypassed);
            Directory.CreateDirectory(Output);
            // Clear every frame, as the boot/Main camera does. A camera-less overlay fixture
            // blends onto its own previous frame and cannot validate a transparent transition.
            var camera = Backdrop = Own(new GameObject("Loading capture backdrop", typeof(Camera))).GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.035f, .065f, .12f);
            camera.cullingMask = 0;
            camera.depth = -100;
        }
        public T Own<T>(T value) where T : Object { objects.Add(value); return value; }
        public T Component<T>() where T : Component
        {
            var root = Own(new GameObject(typeof(T).Name)); root.SetActive(false);
            return root.AddComponent<T>();
        }
        public HeroLoadingTransition Overlay(Transform parent = null)
        {
            var root = Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/HeroLoadingOverlay.prefab"), parent));
            return root.GetComponent<HeroLoadingTransition>();
        }
        public void Dispose()
        {
            StartupInputGuard.Current?.Release();
            for (int i = objects.Count - 1; i >= 0; --i) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            backend.SetValue(null, previousBackend);
            Time.timeScale = scale;
            if (hadMemory) PlayerPrefs.SetString(LoadingHeroMemory.PreferenceKey, memory);
            else PlayerPrefs.DeleteKey(LoadingHeroMemory.PreferenceKey);
        }
    }

    public static IEnumerator Silhouette()
    {
        using var f = new Fixture();
        yield return LocalizationSettings.InitializationOperation;
        f.Backdrop.backgroundColor = new Color(.3f, .55f, .75f);
        var overlay = f.Overlay();
        var shadow = Get<StageEntrySilhouetteView>(overlay, "stageEntrySilhouette");
        var shape = Get<Image>(shadow, "silhouette");
        var group = overlay.View.GetComponent<CanvasGroup>();
        var host = f.Own(new GameObject("Silhouette deferral fixture")); host.SetActive(false);
        var game = host.AddComponent<GameStateManager>();
        var service = host.AddComponent<RewardNotificationService>();
        Set(service, "gameState", game); Set(service, "installed", true); Set(service, "dirty", true);
        int refreshes = 0; service.Changed += () => refreshes++;
        host.SetActive(true);
        Time.timeScale = 0;
        using var session = overlay.BeginStageEntry();
        var completion = session.CompleteAsync();
        Assert.That(shadow.gameObject.activeSelf, Is.True);
        Assert.That(group.alpha, Is.Zero);
        yield return Until(() => shape.rectTransform.localScale.x > 1f);
        Assert.That(group.alpha, Is.Zero, "The silhouette covers the outgoing screen before the blue loader fades in.");
        Assert.That(refreshes, Is.Zero);
        yield return Capture("shadow-growing");
        yield return Until(() => group.alpha > 0f);
        double heroShownAt = Time.realtimeSinceStartupAsDouble;
        yield return Until(() => group.alpha == 1f);
        Assert.That(shape.gameObject.activeSelf, Is.False);
        yield return Capture("shadow-hero-loading", true);
        int authoredCount = overlay.GetComponentsInChildren<Transform>(true).Length; // After first TMP/Spine initialization.
        yield return Until(() => group.alpha == 0f && shape.gameObject.activeSelf);
        Assert.That(Time.realtimeSinceStartupAsDouble - heroShownAt, Is.GreaterThanOrEqualTo(2f),
            "The cover animation cannot consume the hero loading screen's minimum two seconds.");
        Assert.That(overlay.IsVisible && StageEntryLoading.IsVisible && !completion.IsCompleted, Is.True);
        Assert.That(refreshes, Is.Zero, "Keep lobby aggregation deferred through the final silhouette reveal.");
        yield return Until(() => shape.rectTransform.localScale.x < 8f);
        yield return Capture("shadow-revealing");
        yield return Until(() => completion.IsCompleted);
        completion.GetAwaiter().GetResult();
        Assert.That(shadow.gameObject.activeSelf || overlay.IsVisible, Is.False);
        yield return new WaitForEndOfFrame();
        Assert.That(refreshes, Is.EqualTo(1));
        Assert.That(overlay.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(authoredCount));

        using (var normal = overlay.Begin())
            Assert.That(shadow.gameObject.activeSelf, Is.False, "Startup and lobby-return fades do not add a stage silhouette.");
        foreach (bool duringReveal in new[] { false, true })
        {
            using var cancellation = new CancellationTokenSource();
            using var cancelled = overlay.BeginStageEntry(cancellation.Token);
            completion = cancelled.CompleteAsync();
            if (duringReveal)
            {
                yield return Until(() => group.alpha == 1f);
                yield return Until(() => group.alpha == 0f && shape.gameObject.activeSelf);
            }
            else yield return Seconds(.15f);
            cancellation.Cancel();
            using var next = overlay.BeginStageEntry();
            yield return Until(() => completion.IsCompleted);
            Assert.That(completion.IsCanceled, Is.True);
            yield return Seconds(.1f);
            Assert.That(overlay.IsVisible && shadow.gameObject.activeSelf, Is.True,
                "An old cancelled cover/reveal cannot hide the reused silhouette.");
            Assert.That(Get<Image>(shadow, "silhouette"), Is.SameAs(shape));
        }
        using var destroyed = overlay.BeginStageEntry();
        Assert.That(overlay.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(authoredCount));
        completion = destroyed.CompleteAsync();
        Object.DestroyImmediate(overlay.gameObject);
        yield return Until(() => completion.IsCompleted);
        Assert.That(completion.IsCanceled && !HeroLoadingTransition.IsAnyVisible, Is.True);
        File.WriteAllText(Output + "/silhouette.txt", "PASS: original silhouette grows before hero loading, hero loading keeps its own minimum two seconds, silhouette shrinks after fade-out, timeScale 0, shared images reused, startup/return unaffected, stale cover/reveal cancellation and owner destruction, 0 hidden lobby refreshes and 1 on return.\n");
    }

    public static IEnumerator Fades()
    {
        using var f = new Fixture();
        yield return LocalizationSettings.InitializationOperation;
        var overlay = f.Overlay();
        var group = overlay.View.GetComponent<CanvasGroup>();
        var events = f.Own(new GameObject("Fade raycast fixture", typeof(EventSystem))).GetComponent<EventSystem>();
        var raycaster = overlay.GetComponent<GraphicRaycaster>();
        var hits = new List<RaycastResult>();
        void AssertBlocking()
        {
            hits.Clear();
            raycaster.Raycast(new PointerEventData(events) { position = new Vector2(Screen.width * .5f, Screen.height * .5f) }, hits);
            Assert.That(hits.Exists(hit => hit.gameObject == overlay.View.gameObject), Is.True,
                "The authored full-screen image must block input throughout either fade.");
        }
        Time.timeScale = 0;
        using var session = overlay.Begin();
        Assert.That(group.alpha, Is.EqualTo(0f).Within(.01f));
        var covered = session.WaitForCoverAsync();
        yield return Until(() => group.alpha > .35f);
        Assert.That(group.alpha, Is.LessThan(1f));
        Assert.That(covered.IsCompleted, Is.False, "Underlying content must wait for a rendered opaque frame.");
        AssertBlocking();
        yield return Capture("fade-in-middle");
        yield return Until(() => covered.IsCompleted);
        covered.GetAwaiter().GetResult();
        Assert.That(group.alpha, Is.EqualTo(1f));
        group.alpha = 0f;
        yield return new WaitForEndOfFrame();
        AssertBlocking(); // Fully transparent endpoints still consume taps.
        group.alpha = 1f;
        yield return Capture("fade-opaque");
        var completion = session.CompleteAsync();
        Assert.That(session.CompleteAsync(), Is.SameAs(completion), "Repeated completion cannot launch a competing fade.");
        yield return Until(() => group.alpha < .65f);
        Assert.That(group.alpha, Is.GreaterThan(0f));
        Assert.That(overlay.IsVisible && !completion.IsCompleted && HeroLoadingTransition.IsAnyVisible, Is.True);
        AssertBlocking();
        yield return Capture("fade-out-middle");

        // Restart halfway through fade-out: keep the current opacity and reverse smoothly.
        float beforeReplacement = group.alpha;
        using var replacement = overlay.Begin();
        Assert.That(group.alpha, Is.EqualTo(beforeReplacement).Within(.01f));
        var replacementCover = replacement.WaitForCoverAsync();
        yield return Until(() => completion.IsCompleted && replacementCover.IsCompleted);
        Assert.That(completion.IsCanceled, Is.True);
        replacementCover.GetAwaiter().GetResult();
        Assert.That(overlay.IsVisible && HeroLoadingTransition.IsAnyVisible, Is.True);
        Assert.That(group.alpha, Is.EqualTo(1f), "Stale fade-out cannot write alpha into the next presentation.");
        completion = replacement.CompleteAsync();
        yield return Until(() => completion.IsCompleted);
        completion.GetAwaiter().GetResult();
        Assert.That(overlay.IsVisible || HeroLoadingTransition.IsAnyVisible, Is.False);
        Assert.That(group.alpha, Is.EqualTo(1f));
        Assert.That(group.ignoreParentGroups, Is.False);

        // Cancellation during fade-out must leave manual reuse fully visible.
        using var cancellation = new CancellationTokenSource();
        using var cancelled = overlay.Begin(cancellation.Token);
        completion = cancelled.CompleteAsync();
        yield return Until(() => group.alpha > .99f);
        yield return Until(() => group.alpha < .95f);
        cancellation.Cancel();
        yield return Until(() => completion.IsCompleted);
        Assert.That(completion.IsCanceled && !overlay.IsVisible, Is.True);
        overlay.View.Show();
        Assert.That(group.alpha, Is.EqualTo(1f));
        overlay.View.Hide();
        File.WriteAllText(Output + "/fades.txt", "PASS: real-frame fade-in/out at timeScale 0, opaque-frame preparation barrier, raycast blocking during both fades, duplicate completion, restart during fade-out without alpha jump, stale-write/cancellation safety and manual reuse.\n");
    }

    public static IEnumerator Timing()
    {
        using var f = new Fixture();
        yield return LocalizationSettings.InitializationOperation;
        var overlay = f.Overlay();
        var host = f.Own(new GameObject("Loading deferral fixture")); host.SetActive(false);
        var game = host.AddComponent<GameStateManager>();
        var service = host.AddComponent<RewardNotificationService>();
        Set(service, "gameState", game); Set(service, "installed", true); Set(service, "dirty", true);
        int refreshes = 0; service.Changed += () => refreshes++;
        host.SetActive(true);
        Time.timeScale = 0;
        double started = Time.realtimeSinceStartupAsDouble;
        using var first = overlay.Begin();
        float runAt = overlay.View.HeroGraphic.AnimationState.GetCurrent(0).TrackTime;
        var completion = first.CompleteAsync();
        yield return Seconds(.3f);
        Assert.That(completion.IsCompleted, Is.False);
        Assert.That(overlay.IsVisible && StageEntryLoading.IsVisible, Is.True);
        Assert.That(overlay.View.HeroGraphic.AnimationState.GetCurrent(0).TrackTime, Is.GreaterThan(runAt));
        Assert.That(refreshes, Is.Zero, "Ready lobby aggregation must remain deferred under this cover.");
        yield return Until(() => completion.IsCompleted);
        completion.GetAwaiter().GetResult();
        Assert.That(Time.realtimeSinceStartupAsDouble - started, Is.GreaterThanOrEqualTo(2));
        yield return new WaitForEndOfFrame();
        Assert.That(refreshes, Is.EqualTo(1));
        Assert.That(HeroLoadingTransition.IsAnyVisible, Is.False);

        // Work that takes longer than two seconds retains the cover until its owner completes it.
        using var slow = overlay.Begin();
        int before = refreshes;
        yield return Seconds(2.2f);
        Assert.That(overlay.IsVisible, Is.True);
        Assert.That(refreshes, Is.EqualTo(before));
        completion = slow.CompleteAsync();
        yield return Until(() => completion.IsCompleted);
        completion.GetAwaiter().GetResult();
        foreach (var state in new[] { GameState.Playing, GameState.Paused, GameState.Clear, GameState.GameOver })
        {
            Set(game, "currentState", state); Set(service, "dirty", true);
            int hiddenCount = refreshes;
            yield return Seconds(1.05f);
            Assert.That(refreshes, Is.EqualTo(hiddenCount), "Hidden aggregation in " + state);
        }
        int beforeLobby = refreshes;
        Set(game, "currentState", GameState.Ready);
        yield return new WaitForEndOfFrame();
        Assert.That(refreshes, Is.EqualTo(beforeLobby + 1));
        using var old = overlay.Begin();
        var oldCompletion = old.CompleteAsync();
        using var replacement = overlay.Begin();
        yield return Until(() => oldCompletion.IsCompleted);
        Assert.That(oldCompletion.IsCanceled, Is.True);
        Assert.That(overlay.IsVisible, Is.True, "A stale completion must not hide the replacement.");
        replacement.Dispose();
        using var cancellation = new CancellationTokenSource();
        using var cancelled = overlay.Begin(cancellation.Token);
        completion = cancelled.CompleteAsync(); cancellation.Cancel();
        yield return Until(() => completion.IsCompleted);
        Assert.That(completion.IsCanceled, Is.True);
        Assert.That(overlay.IsVisible, Is.False);
        using var destroyed = overlay.Begin();
        completion = destroyed.CompleteAsync();
        Object.DestroyImmediate(overlay.gameObject);
        yield return Until(() => completion.IsCompleted);
        Assert.That(completion.IsCanceled, Is.True);
        Assert.That(HeroLoadingTransition.IsAnyVisible, Is.False);
        File.WriteAllText(Output + "/timing.txt", "PASS: minimum 2 real seconds at timeScale 0, delayed completion, stale/cancelled/destroyed sessions; 0 lobby aggregation while covered and in Playing/Paused/Clear/GameOver, 1 on return.\n");
    }

    static Transform[] TitleControls(BackendStartupLoadingView title) =>
        title.GetComponentsInChildren<Transform>(true).Where(t => !t.TryGetComponent<TMPro.TMP_SubMeshUI>(out _)).ToArray();

    static BackendStartupLoadingView Title(Fixture f, out HeroLoadingTransition overlay)
    {
        // Copy the actual startup Canvas, leaving the network gate in the preview scene.
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BackendStartup.unity");
        GameObject root;
        try
        {
            var gate = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BackendStartupGate>()).Single();
            var source = Get<BackendStartupLoadingView>(gate, "loadingView").GetComponentInParent<Canvas>().rootCanvas;
            source.gameObject.SetActive(false);
            Get<GameObject>(gate, "loginSelection").SetActive(false);
            root = f.Own(Object.Instantiate(source.gameObject));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        var title = root.GetComponentInChildren<BackendStartupLoadingView>(true);
        overlay = Get<HeroLoadingTransition>(title, "heroLoading");
        var authored = TitleControls(title);
        root.SetActive(true);
        title.Init();
        CollectionAssert.AreEqual(authored, TitleControls(title), "Init must reuse the authored hierarchy.");
        return title;
    }

    public static IEnumerator TermsAgreement()
    {
        using var f = new Fixture();
        f.Backdrop.gameObject.AddComponent<AudioListener>();
        yield return LocalizationSettings.InitializationOperation;
        var previous = LocalizationSettings.SelectedLocale;
        var notice = typeof(GuestLoginSession).GetField("pendingSessionNotice", BindingFlags.Static | BindingFlags.NonPublic);
        object savedNotice = notice.GetValue(null);
        const string key = "ProjectS.TermsAgreement";
        string saved = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        try
        {
            PlayerPrefs.SetString(key, "0:1");
            Assert.That(TermsAgreementStore.IsCurrent, Is.False);
            PlayerPrefs.SetString(key, "1:0");
            Assert.That(TermsAgreementStore.IsCurrent, Is.False);
            PlayerPrefs.DeleteKey(key);
            var title = Title(f, out var cover);
            var root = title.transform.parent;
            var popup = root.GetComponentInChildren<TermsAgreementPopup>(true);
            var controls = popup.GetComponentsInChildren<Transform>(true);
            var login = root.Find("Title_Login").gameObject;
            var terms = Get<Toggle>(popup, "terms");
            var privacy = Get<Toggle>(popup, "privacy");
            var all = Get<Toggle>(popup, "agreeAll");
            var confirm = Get<Button>(popup, "confirm");
            var reopen = Get<Button>(popup, "reopen");
            BackendStartupGate StartOffline()
            {
                // Resume to the signed-out notice, never to an actual provider or server.
                notice.SetValue(null, "system.account.session_ended");
                var gate = f.Component<BackendStartupGate>();
                Set(gate, "loadingView", title);
                Set(gate, "termsAgreement", popup);
                Set(gate, "loginSelection", login);
                gate.gameObject.SetActive(true);
                return gate;
            }
            var first = StartOffline();
            yield return Until(() => !cover.IsVisible && popup.isActiveAndEnabled);
            popup.Init();
            var events = f.Own(new GameObject("Agreement input", typeof(EventSystem))).GetComponent<EventSystem>();
            var raycaster = root.GetComponent<GraphicRaycaster>();
            GameObject Hit(Vector2 point)
            {
                var hits = new List<RaycastResult>();
                raycaster.Raycast(new PointerEventData(events) { position = point }, hits);
                Assert.That(hits, Is.Not.Empty);
                return hits[0].gameObject;
            }
            yield return new WaitForEndOfFrame();
            Assert.That(Hit(new Vector2(8, 8)), Is.SameAs(popup.transform.Find("Dialog/Dim").gameObject));
            foreach (string field in new[] { "viewTerms", "viewPrivacy", "confirm", "cancel", "terms", "privacy", "agreeAll" })
            {
                var control = Get<Selectable>(popup, field);
                var hit = Hit(RectTransformUtility.WorldToScreenPoint(null, control.transform.position));
                Assert.That(hit.GetComponentInParent<Selectable>(), Is.SameAs(control), field);
            }
            Assert.That(terms.isOn || privacy.isOn || all.isOn || confirm.interactable, Is.False);
            Assert.That(login.activeSelf || title.IsWaitingForStart || title.TryStartGame(), Is.False);
            first.RetryHandshake();
            Assert.That(Get<bool>(first, "startupAllowed"), Is.False);
            ExecuteEvents.Execute(terms.gameObject, new PointerEventData(events), ExecuteEvents.pointerClickHandler);
            Assert.That(terms.isOn, Is.True);
            confirm.onClick.Invoke();
            Assert.That(confirm.interactable || all.isOn || TermsAgreementStore.IsCurrent, Is.False);
            privacy.isOn = true;
            Assert.That(confirm.interactable && all.isOn, Is.True);
            all.isOn = false;
            Assert.That(terms.isOn || privacy.isOn || confirm.interactable, Is.False);
            all.isOn = true;
            Assert.That(terms.isOn && privacy.isOn && confirm.interactable, Is.True);
            privacy.isOn = false;
            Assert.That(all.isOn || confirm.interactable, Is.False);
            var issues = new List<string>();
            var locales = ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released)
                .Select(l => l.Code).Concat(new[] { "ko" });
            foreach (string code in locales)
            {
                var warmup = LocalizationWarmup.PrepareAsync(code);
                yield return Until(() => warmup.IsCompleted);
                warmup.GetAwaiter().GetResult();
                yield return null;
                yield return Capture("terms-" + code);
                foreach (var label in popup.GetComponentsInChildren<SystemUiLocalizedLabel>())
                {
                    var text = label.GetComponent<TMPro.TMP_Text>();
                    string expected = ProjectSLocalization.GetForLocale(SystemUiCopy.Table, label.Key, code);
                    if (text.text != expected || expected == label.Key || text.isTextOverflowing
                        || text.preferredHeight > text.rectTransform.rect.height + 1
                        || text.textBounds.size.x > text.rectTransform.rect.width + 1)
                        issues.Add(code + " " + label.Key + " " + text.text + " " + text.textBounds.size
                            + " preferredHeight=" + text.preferredHeight + " rect=" + text.rectTransform.rect.size);
                }
                Get<Button>(popup, "cancel").onClick.Invoke();
                Assert.That(reopen.gameObject.activeInHierarchy && !login.activeSelf && !TermsAgreementStore.IsCurrent, Is.True);
                yield return new WaitForEndOfFrame();
                var review = reopen.GetComponentInChildren<TMPro.TMP_Text>();
                if (review.isTextOverflowing || review.textBounds.size.x > review.rectTransform.rect.width + 1)
                    issues.Add(code + " " + review.text + " " + review.textBounds.size);
                reopen.onClick.Invoke();
                Assert.That(all.isOn || terms.isOn || privacy.isOn || confirm.interactable, Is.False);
            }
            Object.DestroyImmediate(first.gameObject);
            yield return Until(() => !popup.gameObject.activeSelf);
            Assert.That(TermsAgreementStore.IsCurrent, Is.False);
            var second = StartOffline();
            yield return Until(() => popup.gameObject.activeSelf);
            all.isOn = true;
            yield return Capture("terms-confirm");
            confirm.onClick.Invoke();
            confirm.onClick.Invoke();
            yield return Until(() => login.activeSelf && TermsAgreementStore.IsCurrent);
            Assert.That(popup.gameObject.activeSelf, Is.False);
            Assert.That(popup.GetComponentsInChildren<Transform>(true)
                .Where(t => !t.TryGetComponent<TMPro.TMP_SubMeshUI>(out _)), Is.EqualTo(controls));
            Object.DestroyImmediate(second.gameObject);
            login.SetActive(false);
            popup.gameObject.SetActive(true); // Simulate an editor preview left visible.
            StartOffline();
            yield return Until(() => login.activeSelf);
            Assert.That(popup.gameObject.activeSelf, Is.False);
            Assert.That(issues, Is.Empty, string.Join("\n", issues));
        }
        finally
        {
            notice.SetValue(null, savedNotice);
            LocalizationSettings.SelectedLocale = previous;
            if (saved == null) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetString(key, saved);
            PlayerPrefs.Save();
        }
        yield return LocalizationSettings.InitializationOperation;
    }

    public static IEnumerator Startup()
    {
        using var f = new Fixture();
        yield return LocalizationSettings.InitializationOperation;
        PlayerPrefs.SetString(LoadingHeroMemory.PreferenceKey, "hero_soni");
        double started = Time.realtimeSinceStartupAsDouble;
        var title = Title(f, out var overlay);
        Assert.That(overlay.IsVisible, Is.True, "Awake covers the first title frame.");
        Assert.That(overlay.View.DisplayedHero.HeroId, Is.EqualTo("hero_soni"));
        var titleGroup = Get<CanvasGroup>(title, "canvasGroup");
        var coverGroup = overlay.View.GetComponent<CanvasGroup>();
        Assert.That(titleGroup.alpha, Is.Zero, "The title must not flash behind the initial fade-in.");
        yield return Until(() => coverGroup.alpha == 1f);
        yield return new WaitForEndOfFrame();
        Assert.That(overlay.View.GetComponent<CanvasRenderer>().GetInheritedAlpha(), Is.EqualTo(1f).Within(.01f),
            "The loading cover must render independently of the concealed parent title.");
        yield return Capture("startup-title-concealed", true);
        title.ShowTitleForInput();
        yield return Capture("startup-before-title");
        yield return Until(() => !overlay.IsVisible);
        Assert.That(Time.realtimeSinceStartupAsDouble - started, Is.GreaterThanOrEqualTo(2));
        Assert.That(title.IsVisible, Is.True, "Login remains available after the initial cover.");

        title.BeginAttempt(null, "Isolated prepared Main");
        yield return Seconds(2.1f);
        Assert.That(overlay.IsVisible, Is.True, "Handshake/preparation can take longer than two seconds.");
        var waiting = title.WaitForStartAsync();
        yield return Until(() => title.IsWaitingForStart);
        Assert.That(waiting.IsCompleted, Is.False);
        Assert.That(Get<Button>(title, "settingsButton").gameObject.activeSelf, Is.True,
            "Returning players retain their title settings button.");
        Assert.That(overlay.IsVisible, Is.False);
        yield return Capture("title-ready");
        var guard = Get<StartupInputGuard>(title, "inputGuard");
        var selected = f.Component<HeroManager>(); Set(selected, "applyOnAwake", false);
        Set(selected, "heroDataSO", new[] { overlay.View.RememberedHero() });
        selected.gameObject.SetActive(true);
        started = Time.realtimeSinceStartupAsDouble;
        Assert.That(title.TryStartGame(), Is.True);
        Assert.That(title.TryStartGame(), Is.False, "Repeated tap cannot start a second transition.");
        Assert.That(overlay.IsVisible, Is.True);
        Assert.That(overlay.View.DisplayedHero, Is.SameAs(selected.GetSelectedHeroData()), "The post-tap cover adopts Main's current owner.");
        Assert.That(titleGroup.alpha, Is.EqualTo(1f), "The outgoing title stays visible until the cover becomes opaque.");
        yield return Until(() => titleGroup.alpha == 0f);
        Assert.That(coverGroup.alpha, Is.EqualTo(1f));
        yield return Capture("title-after-tap", true);
        yield return Until(() => coverGroup.alpha < .65f);
        Assert.That(titleGroup.alpha, Is.Zero, "Fade-out must reveal the prepared entry without a title flash.");
        yield return Capture("title-reveal-middle");
        yield return Until(() => waiting.IsCompleted);
        waiting.GetAwaiter().GetResult();
        Assert.That(StartupInputGuard.Current, Is.SameAs(guard));
        Assert.That(Time.realtimeSinceStartupAsDouble - started, Is.GreaterThanOrEqualTo(2));
        Assert.That(BackendStartupLoadingView.Current, Is.Null);

        title = Title(f, out overlay);
        var controls = TitleControls(title);
        title.BeginAttempt(null, "Failure main");
        title.ShowFailure(new InvalidOperationException("Isolated network failure"));
        title.Init();
        Assert.That(Get<GameObject>(title, "errorPanel").activeSelf, Is.True);
        Assert.That(title.IsFailed && title.IsVisible, Is.True);
        Assert.That(overlay.IsVisible, Is.False, "Failure actions must not be hidden behind the running hero.");
        Assert.That(title.TryStartGame(), Is.False);
        yield return Capture("title-failure");
        title.BeginAttempt(null, "Retry main");
        Assert.That(Get<GameObject>(title, "errorPanel").activeSelf, Is.False);
        CollectionAssert.AreEqual(controls, TitleControls(title), "Retry must reuse the same title controls.");
        Assert.That(overlay.IsVisible, Is.True);
        waiting = title.WaitForStartAsync();
        title.Close();
        yield return Until(() => waiting.IsCompleted);
        Assert.That(waiting.IsCanceled, Is.True);
        Assert.That(HeroLoadingTransition.IsAnyVisible, Is.False);
        File.WriteAllText(Output + "/startup.txt", "PASS: remembered hero before first title frame; first-login minimum; delayed preparation; start prompt then separate minimum 2 seconds; repeated tap; failure/retry/close. No online handshake was sent.\n");
    }

    public static IEnumerator FirstLaunchDirect()
    {
        using var f = new Fixture();
        yield return LocalizationSettings.InitializationOperation;
        var title = Title(f, out var overlay);
        var settingsButton = Get<Button>(title, "settingsButton");
        EditorFirstLaunchTest.Begin();
        try
        {
            var gate = f.Component<BackendStartupGate>();
            Set(gate, "loadingView", title);
            gate.gameObject.SetActive(true);
            Assert.That(settingsButton.gameObject.activeSelf, Is.False,
                "The fresh guest must hide settings before the terms screen appears.");
            gate.gameObject.SetActive(false);
        }
        finally { EditorFirstLaunchTest.End(); }
        title.ShowTitleForInput();
        var state = typeof(BackendSession).GetField("state", BindingFlags.Static | BindingFlags.NonPublic);
        state.SetValue(null, BackendSessionState.NotStarted);
        // Consent may finish while the initial title reveal is still in flight.
        var firstTap = title.WaitForFirstLaunchTapAsync();
        Assert.That(settingsButton.gameObject.activeSelf, Is.False, "First-launch settings are unavailable before Main exists.");
        yield return Until(() => title.IsWaitingForStart);
        Assert.That(overlay.IsVisible, Is.False);
        Assert.That(firstTap.IsCompleted, Is.False);
        Set(title, "readyFrame", Time.frameCount);
        Assert.That(title.TryStartGame(), Is.False, "The frame that reveals the prompt cannot start the game.");
        yield return null;
        Assert.That(title.TryStartGame(), Is.True, "A fresh tap is accepted before the guest handshake.");
        Assert.That(title.TryStartGame(), Is.False, "A repeated tap is ignored.");
        yield return Until(() => firstTap.IsCompleted);
        firstTap.GetAwaiter().GetResult();
        Assert.That(title.IsVisible, Is.True, "The first tap does not expose an unprepared Main scene.");
        title.BeginAttempt(null, "First launch Main", true);
        Assert.That(settingsButton.gameObject.activeSelf, Is.False, "Loading and retry attempts must keep first-launch settings hidden.");
        title.ShowFailure(new InvalidOperationException("Isolated first-launch retry"));
        Assert.That(settingsButton.gameObject.activeSelf, Is.False);
        title.BeginAttempt(null, "First launch retry", true);
        Assert.That(settingsButton.gameObject.activeSelf, Is.False);
        state.SetValue(null, BackendSessionState.Bypassed);
        yield return Seconds(2.1f);
        Assert.That(overlay.IsVisible, Is.True, "The loading cover remains until initialization completes.");
        var group = Get<CanvasGroup>(title, "canvasGroup");
        var show = (Task)typeof(BackendStartupLoadingView).GetMethod("RevealFirstLaunchAsync", Hidden)
            .Invoke(title, new object[] { Get<int>(title, "attempt"), CancellationToken.None });
        yield return Until(() => group.alpha == 0f);
        Assert.That(title.IsWaitingForStart, Is.False, "No second title prompt is shown.");
        Assert.That(overlay.IsVisible, Is.True);
        yield return Until(() => show.IsCompleted);
        show.GetAwaiter().GetResult();
        Assert.That(BackendStartupLoadingView.Current, Is.Null);
        Assert.That(StartupInputGuard.Current, Is.Not.Null, "The arrival must protect tutorial input.");
    }

    public static IEnumerator Stages()
    {
        using var f = new Fixture();
        yield return LocalizationSettings.InitializationOperation;
        var overlay = f.Overlay();
        var profile = f.Component<UserProfileManager>(); profile.SetDataStore(new ProfileStore()); profile.EnsureLoaded();
        var state = f.Component<GameStateManager>();
        var skills = f.Component<SkillManager>();
        var progress = f.Component<SkillProgressManager>(); progress.SetDataStore(new SkillStore());
        var hero = f.Component<HeroManager>(); Set(hero, "applyOnAwake", false);
        Set(hero, "heroDataSO", new[] { overlay.View.RememberedHero() });
        var resetter = f.Component<GameRuntimeResetter>(); Set(resetter, "gameStateManager", state);
        Set(resetter, "heroManager", hero); Set(resetter, "skillManager", skills);
        var lobby = f.Own(new GameObject("Fixture lobby")); var combat = f.Own(new GameObject("Fixture combat"));
        Set(resetter, "lobbyRoots", new[] { lobby }); Set(resetter, "playRoots", new[] { combat });
        var setup = f.Component<GameStartSetupManager>();
        Set(setup, "heroManager", hero); Set(setup, "skillManager", skills); Set(setup, "skillProgressManager", progress);
        Set(setup, "gameStateManager", state); Set(setup, "gameRuntimeResetter", resetter); Set(setup, "loadingTransition", overlay);
        Set(state, "skillManager", skills); Set(state, "skillProgressManager", progress); state.gameObject.SetActive(true);
        var result = f.Component<ResultManager>();
        var exit = f.Component<GameOverUIController>();
        Set(exit, "gameStateManager", state); Set(exit, "runtimeResetter", resetter); Set(exit, "resultManager", result);
        Set(exit, "gameOverRoot", f.Own(new GameObject("Fixture game-over UI"))); Set(exit, "loadingTransition", overlay);
        exit.gameObject.SetActive(true);
        exit.enabled = false; // Exercise the result-button callback without generating a second result in this isolated fixture.
        foreach (int number in new[] { 1, 101, 102 })
        {
            var stage = f.Own(ScriptableObject.CreateInstance<StageSpawnProfile>());
            Set(stage, "stageNumber", number); Set(stage, "recordStageClearProgress", false);
            double started = Time.realtimeSinceStartupAsDouble;
            setup.PrepareAndStartStage(null, stage);
            Assert.That(overlay.IsVisible, Is.True);
            Assert.That(Get<StageEntrySilhouetteView>(overlay, "stageEntrySilhouette").gameObject.activeSelf, Is.True);
            setup.PrepareAndStartStage(null, stage); // Repeated entry remains a single preparation.
            yield return Capture("stage-" + number + "-entry");
            yield return Until(() => Get<CancellationTokenSource>(setup, "stagePreparation") == null);
            Assert.That(state.IsPlaying, Is.True);
            Assert.That(Time.realtimeSinceStartupAsDouble - started, Is.GreaterThanOrEqualTo(2));
            Assert.That(overlay.IsVisible, Is.False);
            state.SetState(number == 101 ? GameState.GameOver : GameState.Clear);
            // Result/settlement is deliberately pending; the exit must keep its cover until persistence succeeds.
            var persisted = new TaskCompletionSource<bool>(); Set(result, "resultSaveTask", persisted.Task);
            Set(result, "hasPresentedResult", false);
            started = Time.realtimeSinceStartupAsDouble;
            var returning = exit.ReturnToLobbyAsync();
            Assert.That(Get<StageEntrySilhouetteView>(overlay, "stageEntrySilhouette").gameObject.activeSelf, Is.False);
            var activeSession = Get<HeroLoadingTransition.Session>(overlay, "current");
            Assert.That(exit.ReturnToLobbyAsync().IsCompleted, Is.True);
            Assert.That(Get<HeroLoadingTransition.Session>(overlay, "current"), Is.SameAs(activeSession));
            yield return Seconds(number == 102 ? 2.2f : .2f);
            Assert.That(overlay.IsVisible && !returning.IsCompleted, Is.True);
            Assert.That(state.IsReady, Is.False, "Do not reset or grant rewards before persistence succeeds.");
            persisted.SetResult(true);
            yield return Until(() => returning.IsCompleted);
            returning.GetAwaiter().GetResult();
            Assert.That(Time.realtimeSinceStartupAsDouble - started, Is.GreaterThanOrEqualTo(2));
            Assert.That(state.IsReady && lobby.activeSelf && !combat.activeSelf, Is.True);
        }

        var monsters = f.Component<MonsterManager>(); Set(monsters, "gameStateManager", state);
        var level = f.Component<HeroInGameLevel>();
        Set(setup, "monsterManager", monsters); Set(setup, "heroInGameLevel", level);
        var bossProfile = f.Own(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(bossProfile, "recordStageClearProgress", false); Set(bossProfile, "localOnlyResult", true);
        Set(bossProfile, "playMode", StagePlayMode.TimedSurvival); Set(bossProfile, "targetDurationSeconds", 180f);
        Set(bossProfile, "endImmediatelyAtDuration", true);
        var config = f.Own(ScriptableObject.CreateInstance<BossContentConfig>());
        Set(config, "combatProfile", bossProfile); Set(config, "startingLevelUps", 0);
        Set(config, "bossData", f.Own(ScriptableObject.CreateInstance<MonsterData>()));
        var boss = f.Component<BossRunSession>(); Set(boss, "content", config);
        boss.ConfigureSeason("fixture", "isolated", "loading-tests"); boss.OpenPreview();
        var authorization = new TaskCompletionSource<bool>();
        var preparation = setup.PrepareAndStartBossRunAsync(boss, _ => authorization.Task);
        Assert.That(Get<StageEntrySilhouetteView>(overlay, "stageEntrySilhouette").gameObject.activeSelf, Is.True);
        yield return Seconds(2.2f);
        Assert.That(overlay.IsVisible && !state.IsPlaying, Is.True);
        Assert.That(boss.AuthorizeRun(new BossRunStartResponse { seasonId = "fixture", contentId = config.ContentId,
            runId = "fixture-run", serverNow = 1, endsAt = 100 }), Is.True);
        authorization.SetResult(true);
        yield return Until(() => preparation.IsCompleted);
        Assert.That(preparation.GetAwaiter().GetResult(), Is.True);
        Assert.That(state.IsPlaying && boss.Phase == BossRunPhase.Running && !overlay.IsVisible, Is.True);
        boss.TryFinishRun(); state.ClearGame(); Set(result, "hasPresentedResult", true);
        var bossReturn = exit.ReturnToLobbyAsync();
        yield return Capture("boss-result-return");
        yield return Until(() => bossReturn.IsCompleted); bossReturn.GetAwaiter().GetResult();
        Assert.That(state.IsReady && !overlay.IsVisible, Is.True);

        boss.ResetToIdle(); boss.OpenPreview();
        using var cancellation = new CancellationTokenSource();
        authorization = new TaskCompletionSource<bool>();
        preparation = setup.PrepareAndStartBossRunAsync(boss, _ => authorization.Task, cancellation.Token);
        yield return Seconds(.15f);
        cancellation.Cancel(); authorization.SetResult(true);
        yield return Until(() => preparation.IsCompleted);
        Assert.That(preparation.IsCanceled, Is.True);
        Assert.That(state.IsReady && !overlay.IsVisible && boss.Phase == BossRunPhase.Idle, Is.True);

        // A rejected persistence request leaves the current result available for another attempt.
        state.ClearGame(); Set(result, "hasPresentedResult", false); Set(result, "resultSaveTask", Task.FromResult(false));
        var rejected = exit.ReturnToLobbyAsync(); yield return Until(() => rejected.IsCompleted);
        Assert.That(state.IsClear && !overlay.IsVisible, Is.True);
        File.WriteAllText(Output + "/stages.txt", "PASS: actual normal/gold/gem entry callbacks, minimum 2 seconds, duplicate entry, pending settlement and result exit, delayed boss authorization/begin/exit, persistence rejection. In-memory player stores; no live server/economy mutations.\n");
    }

    sealed class ProfileStore : IUserProfileDataStore
    {
        public Task<UserProfileData> LoadAsync(CancellationToken token = default) => Task.FromResult(new UserProfileData { level = 100 });
        public Task SaveAsync(UserProfileData value, CancellationToken token = default) => Task.CompletedTask;
    }
    sealed class SkillStore : ISkillProgressDataStore
    {
        public Task<UserSkillCollectionData> LoadAsync(CancellationToken token = default) => Task.FromResult(new UserSkillCollectionData());
        public Task SaveAsync(UserSkillCollectionData value, CancellationToken token = default) => Task.CompletedTask;
    }
}
#endif
