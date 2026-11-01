#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class ShopBoxDropInfoTests
{
    readonly List<Object> created = new();
    readonly List<ShopBoxDropProbability> odds = new();
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    [TearDown]
    public void Cleanup()
    {
        foreach (GameObject go in created.OfType<GameObject>())
            if (go != null && go.TryGetComponent<Camera>(out var camera)) camera.targetTexture = null;
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
    }

    [Test]
    public void OddsUseRollEligibilityAndMergeIdenticalOutcomesWithoutConsumingRandom()
    {
        var gold = Create<RewardItemData>(); var energy = Create<RewardItemData>();
        var pool = Pool(Entry(gold, 10, 100), null, Entry(null, 900, 1),
            Entry(energy, 0, 1), Entry(energy, -10, 1), Entry(gold, 10, 100), Entry(energy, 30, 5));
        Random.State before = Random.state;
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(Random.state, Is.EqualTo(before));
        Assert.That(odds.Count, Is.EqualTo(2));
        Assert.That(odds[0].Probability, Is.EqualTo(.4).Within(1e-12));
        Assert.That(odds[1].Probability, Is.EqualTo(.6).Within(1e-12));
        Assert.That(odds.Sum(x => x.Probability), Is.EqualTo(1).Within(1e-12));
        Assert.That(odds[0].TotalWeight, Is.EqualTo(pool.TotalWeight));
    }

    [Test]
    public void DistinctQuantityRangesStaySeparateAndUseNormalizedRollCounts()
    {
        var item = Create<RewardItemData>();
        var pool = Pool(Entry(item, 1, 1), Entry(item, 2, 2, 4), Entry(item, 1, 0, -3));
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds.Count, Is.EqualTo(2));
        Assert.That(odds[0].QuantityText, Is.EqualTo("x1"));
        Assert.That(odds[0].Probability, Is.EqualTo(.5));
        Assert.That(odds[1].QuantityText, Is.EqualTo("x2–4"));
    }

    [Test]
    public void ZeroOrMissingPoolClearsOldResults()
    {
        var item = Create<RewardItemData>();
        ShopBoxDropProbability.Collect(Pool(Entry(item, 1, 1)), odds);
        ShopBoxDropProbability.Collect(Pool(Entry(item, 0, 1), null), odds);
        Assert.That(odds, Is.Empty);
        ShopBoxDropProbability.Collect(null, odds);
        Assert.That(odds, Is.Empty);
    }

    [TestCase(1, 1000000, "<0.01%")]
    [TestCase(999999, 1000000, ">99.99%")]
    [TestCase(1, 1, "100%")]
    [TestCase(1, 8, "12.5%")]
    public void FormattingDoesNotTurnRareOutcomesIntoZeroOrGuaranteedRewards(int weight, int total, string expected)
        => Assert.That(new ShopBoxDropProbability(null, 1, 1, weight, total).PercentageText, Is.EqualTo(expected));

    [Test]
    public void EveryActualPoolMatchesItsRollWeights()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:ShopBoxDropPool"))
        {
            var pool = AssetDatabase.LoadAssetAtPath<ShopBoxDropPool>(AssetDatabase.GUIDToAssetPath(guid));
            ShopBoxDropProbability.Collect(pool, odds);
            Assert.That(odds.Sum(x => x.Weight), Is.EqualTo(pool.TotalWeight), pool.name);
            if (pool.HasValidEntries) Assert.That(odds.Sum(x => x.Probability), Is.EqualTo(1).Within(1e-12), pool.name);
            foreach (var row in odds)
                Assert.That(row.Weight, Is.EqualTo(pool.Entries.Where(e => e != null && e.IsValid
                    && e.Item == row.Item && e.MinCount == row.MinCount && e.MaxCount == row.MaxCount).Sum(e => pool.GetSelectionWeight(e))));
        }
    }

    [Test]
    public void MainInformationButtonsOpenTheMatchingPopupAndCloseIsWired()
    {
        WithMain(view =>
        {
            Assert.That(view.gameObject.activeSelf, Is.False);
            foreach (var pair in new[] { ("NormalBox", "OpenNormal"), ("EpicBox", "OpenEpic") })
            {
                Button button = view.transform.parent.Find(ProjectSShopBoxDropInfoInstaller.BoxCards + pair.Item1 + "/Button_Info").GetComponent<Button>();
                Assert.That(button.onClick.GetPersistentTarget(0), Is.SameAs(view));
                Assert.That(button.onClick.GetPersistentMethodName(0), Is.EqualTo(pair.Item2));
                Assert.That(button.GetComponent<Image>().raycastTarget, Is.True);
            }
            Assert.That(view.closeButton.onClick.GetPersistentMethodName(0), Is.EqualTo("Close"));
            Assert.That(view.transform.Find("Dimed").GetComponent<Button>().onClick.GetPersistentMethodName(0), Is.EqualTo("Close"));
            Assert.That(view.rowTemplate.gameObject.activeSelf, Is.False);
            Assert.That(view.scrollRect.horizontal, Is.False);
            Assert.That(view.scrollRect.viewport.GetComponent<RectMask2D>(), Is.Not.Null);
        });
    }

    [Test]
    public void OpenViewRefreshesEditedWeightsNewRowsPoolReplacementAndEmptyState()
    {
        WithMain(source =>
        {
            var clone = Object.Instantiate(source.gameObject); created.Add(clone);
            var view = clone.GetComponent<ShopBoxDropInfoPopup>();
            var managerObject = new GameObject("Test manager"); created.Add(managerObject);
            managerObject.SetActive(false);
            var manager = managerObject.AddComponent<ShopBoxManager>();
            var item = Create<RewardItemData>(); Set(item, "itemName", "Test reward");
            var other = Create<RewardItemData>(); Set(other, "itemName", "Other reward");
            var entry = Entry(item, 1, 7);
            var pool = Pool(entry, Entry(other, 3, 2));
            var box = Create<ShopBoxData>(); Set(box, "dropPool", pool);
            manager.normalBoxData = box;
            manager.epicBoxData = Create<ShopBoxData>();
            Set(manager.epicBoxData, "dropPool", Pool(Entry(other, 1, 9)));
            view.boxManager = manager;
            view.OpenNormal();
            Assert.That(view.boxIcon.sprite, Is.SameAs(source.normalBoxCardIcon.sprite));
            Assert.That(ActiveRows(view)[0].probability.text, Is.EqualTo("25%"));
            Set(entry, "weight", 3);
            Set(view, "nextRefresh", -1f);
            typeof(ShopBoxDropInfoPopup).GetMethod("Update", Fields).Invoke(view, null);
            Assert.That(ActiveRows(view)[0].probability.text, Is.EqualTo("50%"));

            Set(box, "dropPool", Pool(Entry(other, 1, 10)));
            view.Refresh();
            Assert.That(ActiveRows(view).Length, Is.EqualTo(1));
            Assert.That(ActiveRows(view)[0].quantity.text, Is.EqualTo("x10"));
            Assert.That(ActiveRows(view)[0].probability.text, Is.EqualTo("100%"));
            Set(box, "dropPool", Pool(Entry(item, 1, 1), Entry(other, 1, 2), Entry(other, 1, 3)));
            view.Refresh();
            Assert.That(ActiveRows(view).Length, Is.EqualTo(3));
            Set(box, "dropPool", null);
            view.Refresh();
            Assert.That(ActiveRows(view), Is.Empty);
            Assert.That(view.emptyMessage.gameObject.activeSelf, Is.True);
            view.OpenEpic();
            Assert.That(view.boxIcon.sprite, Is.SameAs(source.epicBoxCardIcon.sprite));
            Assert.That(view.CurrentBox, Is.SameAs(manager.epicBoxData));
            Assert.That(ActiveRows(view)[0].quantity.text, Is.EqualTo("x9"));
            view.Close();
            Assert.That(view.gameObject.activeSelf, Is.False);
        });
    }

    static ShopBoxDropInfoRow[] ActiveRows(ShopBoxDropInfoPopup view)
        => view.scrollRect.content.GetComponentsInChildren<ShopBoxDropInfoRow>(true).Where(x => x.gameObject.activeSelf).ToArray();

    [Test]
    public void DragStartingOnSkillIconScrollsToLastRewardAndRefreshPreservesPosition()
    {
        WithMain(source =>
        {
            var canvasObject = new GameObject("Drag test canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            created.Add(canvasObject);
            var canvas = canvasObject.GetComponent<Canvas>();
            // Edit Mode has no guaranteed Game View render. Render this isolated canvas once
            // so GraphicRaycaster has real graphic depths and a deterministic screen rectangle.
            var cameraObject = new GameObject("Drag test camera", typeof(Camera));
            created.Add(cameraObject);
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 1266;
            camera.transform.position = new Vector3(0, 0, -10);
            var target = new RenderTexture(1170, 2532, 24);
            created.Add(target);
            camera.targetTexture = target;
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1170, 2532);
            var view = Object.Instantiate(source, canvas.transform);
            view.OpenNormal();
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(view.scrollRect.content);
            Canvas.ForceUpdateCanvases();
            var scroll = view.scrollRect;
            scroll.Rebuild(CanvasUpdate.PostLayout);
            camera.Render();
            Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
            var rows = ActiveRows(view);
            var skillRow = rows.First(x => x.itemFrame.skillframe_s.gameObject.activeSelf);
            var skill = (RectTransform)skillRow.itemFrame.skillframe_s.occupied.transform;
            var frame = (RectTransform)skillRow.itemFrame.transform;
            Assert.That(Vector3.Distance(skill.TransformPoint(skill.rect.center), frame.TransformPoint(frame.rect.center)), Is.LessThan(.1f));

            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(camera, skill.TransformPoint(skill.rect.center))
            };
            var hits = new List<RaycastResult>();
            canvasObject.GetComponent<GraphicRaycaster>().Raycast(pointer, hits);
            Assert.That(hits, Is.Not.Empty);
            Assert.That(ExecuteEvents.GetEventHandler<IDragHandler>(hits[0].gameObject), Is.SameAs(scroll.gameObject));
            pointer.pointerPressRaycast = hits[0];
            scroll.OnInitializePotentialDrag(pointer);
            scroll.OnBeginDrag(pointer);
            float before = scroll.content.anchoredPosition.y;
            pointer.position += Vector2.up * 100;
            scroll.OnDrag(pointer);
            Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(before + 20));
            Vector2 draggedPosition = scroll.content.anchoredPosition;
            view.Refresh();
            Assert.That(scroll.content.anchoredPosition, Is.EqualTo(draggedPosition));
            scroll.OnEndDrag(pointer);
            scroll.verticalNormalizedPosition = 0;
            var last = (RectTransform)rows.Last().transform;
            Vector2 lastCenter = scroll.viewport.InverseTransformPoint(last.TransformPoint(last.rect.center));
            Assert.That(scroll.viewport.rect.Contains(lastCenter), Is.True);
            camera.targetTexture = null;
        });
    }

    static void WithMain(System.Action<ShopBoxDropInfoPopup> action)
    {
        Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        try { action(scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<ShopBoxDropInfoPopup>(true)).Single()); }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    T Create<T>() where T : ScriptableObject { T result = ScriptableObject.CreateInstance<T>(); created.Add(result); return result; }
    ShopBoxDropPool Pool(params WeightedRewardEntry[] entries) { var pool = Create<ShopBoxDropPool>(); Set(pool, "entries", entries); return pool; }
    static WeightedRewardEntry Entry(RewardItemData item, int weight, int min, int? max = null)
    {
        var entry = new WeightedRewardEntry();
        Set(entry, "item", item); Set(entry, "weight", weight); Set(entry, "minCount", min); Set(entry, "maxCount", max ?? min);
        return entry;
    }
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Fields).SetValue(target, value);
}
#endif
