#if UNITY_INCLUDE_TESTS
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class BossStageEntryMotionPlayModeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject page;
    BossStageEntryView view;
    BossStageEntryMotion motion;
    Image artwork;
    RectTransform title;
    Sprite original;
    Sprite layer;
    float originalTimeScale;
    readonly Vector2 titlePosition = new(0f, 700f);

    [SetUp]
    public void SetUp()
    {
        originalTimeScale = Time.timeScale;
        if (!Application.isPlaying) Assert.Ignore("Run the motion lifecycle checks in Play Mode.");
        original = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f);
        layer = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f);
        page = new GameObject("BossStageEntry", typeof(RectTransform), typeof(Canvas));
        page.SetActive(false);
        view = page.AddComponent<BossStageEntryView>();
        artwork = new GameObject("Artwork", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        artwork.transform.SetParent(page.transform, false);
        artwork.rectTransform.sizeDelta = new Vector2(887f, 1774f);
        artwork.sprite = original;
        title = (RectTransform)new GameObject("Title", typeof(RectTransform)).transform;
        title.SetParent(page.transform, false);
        title.anchoredPosition = titlePosition;
        motion = page.AddComponent<BossStageEntryMotion>();
        Set("artwork", artwork);
        Set("cleanBackground", layer);
        Set("bossSprite", layer);
        Set("heroSprites", new[] { layer, layer, layer });
        Set("glowSprite", layer);
        Set("sparkSprite", layer);
        Set("roundSprite", layer);
        Set("introTargets", new[] { title });
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = originalTimeScale;
        if (page != null) Object.DestroyImmediate(page);
        if (original != null) Object.DestroyImmediate(original);
        if (layer != null) Object.DestroyImmediate(layer);
    }

    [Test]
    public void MotionAndEntranceContinueWhileGameplayIsPaused()
    {
        Time.timeScale = 0f;
        view.Show();
        Assert.That(((Tween)Get("battleTween")).IsTimeScaleIndependent(), Is.True);
        Assert.That(((Tween)Get("entranceTween")).IsTimeScaleIndependent(), Is.True);
        AdvanceMotion(0.12f);
        RectTransform boss = (RectTransform)artwork.transform.Find("SeasonBattleMotion/Boss");
        Vector2 firstPosition = boss.anchoredPosition;
        float firstAlpha = title.GetComponent<CanvasGroup>().alpha;
        AdvanceMotion(0.18f);
        Assert.That(Vector2.Distance(firstPosition, boss.anchoredPosition), Is.GreaterThan(0.1f));
        Assert.That(title.GetComponent<CanvasGroup>().alpha, Is.GreaterThan(firstAlpha));
        Assert.That(artwork.sprite, Is.SameAs(layer));
        foreach (Image image in artwork.transform.Find("SeasonBattleMotion").GetComponentsInChildren<Image>())
            Assert.That(image.raycastTarget, Is.False, "Effects must not intercept menu input.");
    }

    [Test]
    public void ClosingDuringEntranceRestoresControlsAndReopeningReusesLayers()
    {
        view.Show();
        AdvanceMotion(0.08f);
        Assert.That(title.anchoredPosition, Is.Not.EqualTo(titlePosition));
        int count = page.GetComponentsInChildren<Transform>(true).Length;
        Tween firstTween = (Tween)Get("battleTween");
        view.Hide();
        Assert.That(firstTween.IsActive(), Is.False);
        Assert.That(Get("battleTween"), Is.Null);
        Assert.That(Get("entranceTween"), Is.Null);
        Assert.That(artwork.sprite, Is.SameAs(original));
        Assert.That(title.anchoredPosition, Is.EqualTo(titlePosition));
        Assert.That(title.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
        Assert.That(artwork.transform.Find("SeasonBattleMotion").gameObject.activeSelf, Is.False);
        for (int i = 0; i < 3; i++)
        {
            view.Show();
            AdvanceMotion(1f / 60f);
            Assert.That(page.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(count));
            Assert.That(((Tween)Get("battleTween")).IsActive(), Is.True);
            view.Hide();
        }
    }

    [Test]
    public void AmbientLoopHasNoPoseOrOpacityJumpAtItsBoundary()
    {
        view.Show();
        Call("KillTweens");
        Call("RenderBattle", 0f);
        Transform root = artwork.transform.Find("SeasonBattleMotion");
        Image[] images = root.GetComponentsInChildren<Image>();
        var positions = new Vector3[images.Length];
        var colors = new Color[images.Length];
        for (int i = 0; i < images.Length; i++)
        {
            positions[i] = images[i].transform.localPosition;
            colors[i] = images[i].color;
        }
        Call("RenderBattle", 6.6f);
        for (int i = 0; i < images.Length; i++)
        {
            Assert.That(Vector3.Distance(positions[i], images[i].transform.localPosition), Is.LessThan(0.002f), images[i].name);
            Assert.That(Vector4.Distance(colors[i], images[i].color), Is.LessThan(0.002f), images[i].name);
        }
    }

    [Test]
    public void DestroyingTheViewKillsItsOwnedTweens()
    {
        view.Show();
        Tween battle = (Tween)Get("battleTween");
        Tween entrance = (Tween)Get("entranceTween");
        Object.DestroyImmediate(page);
        Assert.That(battle.IsActive(), Is.False);
        Assert.That(entrance.IsActive(), Is.False);
    }

    void AdvanceMotion(float unscaledDeltaTime)
    {
        // Assembly-CSharp has NUnit but no UnityTest reference. Advance only these
        // tweens with zero scaled time, preserving their real update settings.
        ((Tween)Get("battleTween"))?.ManualUpdate(0f, unscaledDeltaTime);
        ((Tween)Get("entranceTween"))?.ManualUpdate(0f, unscaledDeltaTime);
    }

    object Get(string field) => typeof(BossStageEntryMotion).GetField(field, Private).GetValue(motion);
    void Set(string field, object value) => typeof(BossStageEntryMotion).GetField(field, Private).SetValue(motion, value);
    void Call(string method, params object[] args) => typeof(BossStageEntryMotion).GetMethod(method, Private).Invoke(motion, args);
}
#endif
