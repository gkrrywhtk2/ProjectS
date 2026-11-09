#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BossRankingRowSkillsTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    Fixture fixture;
    [SetUp] public void SetUp() => fixture = new Fixture();
    [TearDown] public void TearDown() => fixture?.Dispose();

    [Test]
    public void SavedMainRowsReuseTheSkillPagesOriginalFrameArtAndGeometry()
    {
        var source = AssetDatabase.LoadAssetAtPath<SkillFrame>(ProjectSBossRankingInstaller.SkillFrameSourcePath);
        var rows = fixture.popup.GetComponentsInChildren<BossRankingRecordSkills>(true);
        Assert.That(rows.Length, Is.EqualTo(10));
        foreach (var row in rows)
        {
            Assert.That(row.slots.Length, Is.EqualTo(5));
            Assert.That(row.transform.Find("Icon_Flag").gameObject.activeSelf, Is.False);
            foreach (var slot in row.slots)
            {
                Assert.That(slot.border.sprite, Is.SameAs(source.border.sprite));
                Assert.That(slot.transform.Find("Bg").GetComponent<Image>().sprite,
                    Is.SameAs(source.transform.Find("Bg").GetComponent<Image>().sprite));
                Assert.That(slot.border.type, Is.EqualTo(Image.Type.Sliced));
                Assert.That(((RectTransform)slot.transform).sizeDelta, Is.EqualTo(((RectTransform)source.transform).sizeDelta));
                Assert.That(slot.icon.rectTransform.sizeDelta, Is.EqualTo(source.icon.rectTransform.sizeDelta));
                Assert.That(slot.transform.localScale.x, Is.EqualTo(slot.transform.localScale.y));
                Assert.That(slot.GetComponent<SkillFrame>(), Is.Null);
                Assert.That(slot.GetComponentsInChildren<Selectable>(true), Is.Empty);
                Assert.That(slot.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget), Is.True);
            }
        }
    }

    [Test]
    public void RecordSkillsUseRemoteIdsAndExactUpgradeLevelsWithoutChangingDefinitions()
    {
        var entry = ProjectSBossRankingValidation.Entry(1, 34828, "Player", 5);
        var definitions = (SkillDefinitionSO[])Get(fixture.popup, "recordSkillDefinitions");
        var before = definitions.Select(JsonUtility.ToJson).ToArray();
        fixture.Bind(fixture.row, entry);
        var slots = fixture.row.GetComponent<BossRankingRecordSkills>().slots;
        for (int i = 0; i < slots.Length; i++)
        {
            var record = entry.recordLoadout.skills[i];
            Assert.That(slots[i].icon.sprite, Is.SameAs(definitions.Single(s => s.SkillId == record.skillId).Icon));
            Assert.That(slots[i].levelLabel.text, Is.EqualTo(PublicProfileLocalization.Get("profile.skillLevel", "Lv.{0}", record.level)));
        }
        Assert.That(slots[0].levelLabel.text, Does.EndWith("0"));
        Assert.That(definitions.Select(JsonUtility.ToJson), Is.EqualTo(before));
    }

    [Test]
    public void RebindingFiveTwoAndMissingRecordsClearsPreviouslyVisibleIcons()
    {
        var view = fixture.row.GetComponent<BossRankingRecordSkills>();
        fixture.Bind(fixture.row, ProjectSBossRankingValidation.Entry(1, 10, "A", 5));
        fixture.Bind(fixture.row, ProjectSBossRankingValidation.Entry(2, 5, "B", 2));
        Assert.That(view.slots.Select(s => s.gameObject.activeSelf), Is.EqualTo(new[] { true, true, false, false, false }));
        fixture.Bind(fixture.row, ProjectSBossRankingValidation.Entry(3, 0, "C", 0));
        Assert.That(view.slots.All(s => !s.gameObject.activeSelf && s.icon.sprite == null && s.levelLabel.text == ""), Is.True);
        Assert.That(view.unavailableLabel.gameObject.activeSelf, Is.True);
        Assert.That(view.unavailableLabel.text, Is.EqualTo("정보 없음"));
        Assert.That(view.scoreLabel.text, Is.EqualTo("0"));
    }

    [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)]
    public void InvalidRecordsCannotLeaveAnotherPlayersSkillsVisible(int invalid)
    {
        fixture.Bind(fixture.row, ProjectSBossRankingValidation.Entry(1, 10, "A", 5));
        var entry = ProjectSBossRankingValidation.Entry(2, 5, "B", 5);
        switch (invalid)
        {
            case 0: entry.recordLoadout.schemaVersion = 2; break;
            case 1: entry.recordLoadout.skills[1].skillId = entry.recordLoadout.skills[0].skillId; break;
            case 2: entry.recordLoadout.skills[0].level = 21; break;
            case 3: entry.recordLoadout.skills[0] = null; break;
            case 4: entry.recordLoadout.heroLevel = 0; break;
            case 5: entry.recordLoadout.skills = Array.Empty<BossRecordSkill>(); break;
        }
        fixture.Bind(fixture.row, entry);
        var view = fixture.row.GetComponent<BossRankingRecordSkills>();
        Assert.That(view.unavailableLabel.gameObject.activeSelf, Is.True);
        Assert.That(view.slots.All(s => !s.gameObject.activeSelf && s.icon.sprite == null), Is.True);
    }

    [Test]
    public void UnknownSkillsHaveNeutralFramesInsteadOfThePreviousPlayersArtwork()
    {
        fixture.Bind(fixture.row, ProjectSBossRankingValidation.Entry(1, 10, "A", 5));
        var entry = ProjectSBossRankingValidation.Entry(2, 5, "B", 1);
        entry.recordLoadout.skills[0].skillId = int.MaxValue;
        fixture.Bind(fixture.row, entry);
        var slot = fixture.row.GetComponent<BossRankingRecordSkills>().slots[0];
        Assert.That(slot.gameObject.activeSelf, Is.True);
        Assert.That(slot.icon.sprite, Is.Null);
        Assert.That(slot.icon.enabled, Is.False);
        Assert.That(slot.border.color, Is.EqualTo(Color.white));
    }

    [Test]
    public void RankingRebindClearsLegacyProfileCallbacksAndAddsNoNewClickHandlers()
    {
        int calls = 0;
        var action = fixture.row.gameObject.AddComponent<BossRankingRowProfileButton>();
        var entry = ProjectSBossRankingValidation.Entry(1, 10, "A", 5);
        action.Bind(entry, _ => calls++);
        fixture.Bind(fixture.row, entry);
        action.OnPointerClick(new PointerEventData(null) { button = PointerEventData.InputButton.Left, eligibleForClick = true });
        Assert.That(calls, Is.Zero);
        Assert.That(action.enabled, Is.False);
        Assert.That(fixture.popup.GetComponentsInChildren<PlayerPublicProfilePopup>(true), Is.Empty);
        Assert.That(fixture.popup.GetComponentsInChildren<BossRankingRowProfileButton>(true).Length, Is.EqualTo(1));
    }

    [Test]
    public void FiftyRanksCloneCompleteIndependentRowsAndKeepScoresInTheirOwnColumn()
    {
        var ids = new HashSet<int>();
        for (int i = 0; i < 50; i++)
        {
            var row = fixture.Rank(i);
            fixture.Bind(row, ProjectSBossRankingValidation.Entry(i + 1, 999999999999, "<b>LongNickname_긴이름_日本語</b>", i % 5 + 1));
            var view = row.GetComponent<BossRankingRecordSkills>();
            foreach (var slot in view.slots) Assert.That(ids.Add(slot.GetInstanceID()), Is.True);
            Assert.That(view.scoreLabel.text, Is.EqualTo("999,999,999,999"));
            var name = row.Find("Text_Name").GetComponent<TMP_Text>();
            Assert.That(name.richText, Is.False);
            Assert.That(name.overflowMode, Is.EqualTo(TextOverflowModes.Ellipsis));
            Assert.That(view.slots.Count(s => s.gameObject.activeSelf), Is.EqualTo(i % 5 + 1));
        }
        Assert.That(fixture.popup.GetComponentsInChildren<BossRankingRowProfileButton>(true), Is.Empty);
    }

    // Called by the separate Play Mode assembly so OnEnable, localization and ScrollRect
    // execute in the real PlayerLoop, while ranking data remains offline test input.
    public static IEnumerator VerifyPlayerLoop()
    {
        Assert.That(Application.isPlaying, Is.True);
        using var state = new Fixture();
        for (int i = 0; i < 50; i++)
        {
            var row = state.Rank(i); row.gameObject.SetActive(true);
            state.Bind(row, ProjectSBossRankingValidation.Entry(i + 1, 999999999999, "LongNickname_긴이름_日本語", i % 5 + 1));
        }
        state.popup.gameObject.SetActive(true);
        state.root.SetActive(true);
        yield return null;
        var view = state.row.GetComponent<BossRankingRecordSkills>();
        var frameIds = state.popup.GetComponentsInChildren<BossRankingSkillIcon>(true).Select(s => s.GetInstanceID()).ToArray();
        for (int cycle = 0; cycle < 2; cycle++)
            foreach (string code in new[] { "ko", "en", "ja", "pt-PT", "pt-BR", "ko" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                state.Bind(state.row, ProjectSBossRankingValidation.Entry(1, 999999999999, "Player", 5));
                yield return null;
                Assert.That(view.scoreLabel.text, Is.EqualTo(999999999999L.ToString("N0", ProjectSLocalization.CultureFor())));
                foreach (var slot in view.slots)
                {
                    Assert.That(slot.levelLabel.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, code)));
                    slot.levelLabel.ForceMeshUpdate();
                    var bounds = slot.levelLabel.textBounds;
                    var area = slot.levelLabel.rectTransform.rect;
                    Assert.That(bounds.min.x, Is.GreaterThanOrEqualTo(area.xMin - 1), code);
                    Assert.That(bounds.max.x, Is.LessThanOrEqualTo(area.xMax + 1), code);
                }
                Assert.That(view.slots[1].levelLabel.text, Is.EqualTo(PublicProfileLocalization.Get("profile.skillLevel", "Lv.{0}", 20)));
                state.row.gameObject.SetActive(false);
                state.Bind(state.row, ProjectSBossRankingValidation.Entry(1, 450, "Player", 0));
                yield return null;
                state.row.gameObject.SetActive(true);
                yield return null;
                Assert.That(view.unavailableLabel.text, Is.EqualTo(PublicProfileLocalization.Get("profile.recordMissingShort", "No data")));
                Assert.That(view.slots.All(s => !s.gameObject.activeSelf), Is.True);
            }
        var events = new GameObject("Ranking test events", typeof(EventSystem));
        try
        {
            var scroll = state.popup.GetComponentInChildren<ScrollRect>();
            scroll.verticalNormalizedPosition = 1;
            Canvas.ForceUpdateCanvases();
            var data = new PointerEventData(events.GetComponent<EventSystem>()) {
                button = PointerEventData.InputButton.Left, eligibleForClick = true,
                position = RectTransformUtility.WorldToScreenPoint(null, scroll.viewport.position) };
            float before = scroll.content.anchoredPosition.y;
            ExecuteEvents.ExecuteHierarchy(state.row.gameObject, data, ExecuteEvents.beginDragHandler);
            data.position += Vector2.up * 200; data.delta = Vector2.up * 200;
            ExecuteEvents.ExecuteHierarchy(state.row.gameObject, data, ExecuteEvents.dragHandler);
            ExecuteEvents.ExecuteHierarchy(state.row.gameObject, data, ExecuteEvents.endDragHandler);
            ExecuteEvents.ExecuteHierarchy(state.row.gameObject, data, ExecuteEvents.pointerClickHandler);
            yield return null;
            Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(before));
            Assert.That(Object.FindObjectsByType<PlayerPublicProfilePopup>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
            state.root.SetActive(false); yield return null;
            state.root.SetActive(true); yield return null;
            Assert.That(state.popup.GetComponentsInChildren<BossRankingSkillIcon>(true).Select(s => s.GetInstanceID()), Is.EqualTo(frameIds));
        }
        finally { Object.DestroyImmediate(events); }
        var movedScene = SceneManager.CreateScene("Ranking lifecycle destination");
        try
        {
            SceneManager.MoveGameObjectToScene(state.root, movedScene);
            yield return null;
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("ja");
            yield return null;
            Assert.That(view.unavailableLabel.text, Is.EqualTo("情報なし"));
            SceneManager.MoveGameObjectToScene(state.root, SceneManager.GetActiveScene());
        }
        finally { SceneManager.UnloadSceneAsync(movedScene); }
    }

    static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
    static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    sealed class Fixture : IDisposable
    {
        readonly KoreanTypographyLifecyclePlayModeTests localization = new();
        public readonly GameObject root;
        public readonly BossRankingPopup popup;
        public readonly Transform row;
        public Fixture()
        {
            localization.SetUpForEditorCapture();
            root = new GameObject("Boss ranking fixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.SetActive(false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1170, 2532); scaler.matchWidthOrHeight = 0;
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
            try
            {
                var roots = scene.GetRootGameObjects();
                var source = roots.SelectMany(r => r.GetComponentsInChildren<BossRankingPopup>(true)).Single();
                popup = Object.Instantiate(source, root.transform);
                Set(popup, "showRequested", true);
                foreach (var behaviour in popup.GetComponentsInChildren<MonoBehaviour>(true))
                    if (!(behaviour is UIBehaviour) && !(behaviour is UiTextStyle)
                        && !(behaviour is BossRankingRecordSkills) && !(behaviour is BossRankingSkillIcon)) behaviour.enabled = false;
                foreach (var animator in popup.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                var icons = Object.Instantiate(roots.SelectMany(r => r.GetComponentsInChildren<ProfileIcon>(true)).First(), root.transform);
                icons.gameObject.SetActive(false); Set(popup, "iconCatalog", icons);
                var content = popup.transform.Find("ScrollRect/Viewport/Content");
                Set(popup, "listContent", content);
                var rows = (List<RectTransform>)Get(popup, "rankRows");
                for (int i = 1; i <= 9; i++) rows.Add((RectTransform)content.Find($"List ({i})"));
                foreach (Transform child in content) child.gameObject.SetActive(false);
                row = rows[0];
                var rect = (RectTransform)popup.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        public void Bind(Transform target, BossRankingEntry entry) => typeof(BossRankingPopup).GetMethod("BindRow", Private).Invoke(popup, new object[] { target, entry });
        public RectTransform Rank(int index) => (RectTransform)typeof(BossRankingPopup).GetMethod("GetRankRow", Private).Invoke(popup, new object[] { index });
        public void Dispose() { Object.DestroyImmediate(root); localization.TearDown(); }
    }
}
#endif
