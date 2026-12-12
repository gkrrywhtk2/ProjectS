#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public sealed class ShopBoxPresentationTests
{
    private readonly List<UnityEngine.Object> created = new();
    private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null)
            {
                UnityEngine.Object.DestroyImmediate(created[i]);
            }
        }
        created.Clear();
    }

    [TestCase(1170, 2532)]
    [TestCase(1080, 1920)]
    [TestCase(1536, 2048)]
    [TestCase(1920, 1080)]
    public void VideoFillsViewportWithoutDistortingItsTexture(int width, int height)
    {
        RectTransform viewport = Create<RectTransform>();
        viewport.sizeDelta = new Vector2(width, height);
        RawImage image = Create<RawImage>();
        image.transform.SetParent(viewport, false);
        image.rectTransform.sizeDelta = new Vector2(-449f, 0f);
        AspectRatioFitter fitter = image.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = 0.4622f;
        Texture2D texture = new(18, 32);
        created.Add(texture);
        image.texture = texture;

        typeof(ShopBoxManager).GetMethod("ConfigureVideoImage", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { image });

        Assert.That(image.rectTransform.rect.size, Is.EqualTo(viewport.rect.size));
        Assert.That(fitter.enabled, Is.False);
        Rect uv = image.uvRect;
        Assert.That(uv.xMin, Is.GreaterThanOrEqualTo(0f));
        Assert.That(uv.yMin, Is.GreaterThanOrEqualTo(0f));
        Assert.That(uv.xMax, Is.LessThanOrEqualTo(1f));
        Assert.That(uv.yMax, Is.LessThanOrEqualTo(1f));
        Assert.That(uv.center.x, Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(uv.center.y, Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(uv.width * texture.width / (uv.height * texture.height),
            Is.EqualTo((float)width / height).Within(0.0001f));
    }

    [TestCase(ShopBoxGrade.Normal)]
    [TestCase(ShopBoxGrade.Epic)]
    public void CoverStaysVisibleUntilFirstFrameAndRewardsStayHidden(ShopBoxGrade grade)
    {
        ShopBoxManager manager = CreatePresentation();
        RawImage video = grade == ShopBoxGrade.Epic ? manager.epicBoxAnim : manager.boxAnim;
        GameObject cover = grade == ShopBoxGrade.Epic ? manager.epicTapitnow : manager.tapitnow;
        Begin(manager, grade, video, cover);

        Assert.That(cover.activeSelf, Is.True);
        Assert.That(cover.GetComponent<Button>().interactable, Is.False);
        Assert.That(video.gameObject.activeSelf, Is.False);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);

        VideoPlayer player = Create<VideoPlayer>();
        Set(manager, "currentBoxVideoPlayer", player);
        Call(manager, "OnBoxVideoFrameReady", player, 0L);

        Assert.That(video.gameObject.activeSelf, Is.True);
        Assert.That(manager.tapitnow.activeSelf, Is.False);
        Assert.That(manager.epicTapitnow.activeSelf, Is.False);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void MissingVideoRevealsRewardsAndRepeatedSkipDoesNothing()
    {
        ShopBoxManager manager = CreatePresentation();
        Begin(manager, ShopBoxGrade.Normal, manager.boxAnim, manager.tapitnow);
        Call(manager, "StartPreparedVideo");

        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.True);
        Assert.That(manager.tapitnow.activeSelf, Is.False);
        Assert.That(manager.boxAnim.gameObject.activeSelf, Is.False);
        int version = Get<int>(manager, "presentationVersion");
        manager.SkipBoxAnim();
        Assert.That(Get<int>(manager, "presentationVersion"), Is.EqualTo(version));
    }

    [Test]
    public void DisableCancelsPresentationAndRestoresInput()
    {
        ShopBoxManager manager = CreatePresentation();
        Begin(manager, ShopBoxGrade.Epic, manager.epicBoxAnim, manager.epicTapitnow);
        Call(manager, "OnDisable");

        Assert.That(manager.boxAnim.gameObject.activeSelf, Is.False);
        Assert.That(manager.epicBoxAnim.gameObject.activeSelf, Is.False);
        Assert.That(manager.epicTapitnow.activeSelf, Is.False);
        Assert.That(manager.epicTapitnow.GetComponent<Button>().interactable, Is.True);
        Assert.That(Get<bool>(manager, "presentationInProgress"), Is.False);
    }

    [Test]
    public void SkipWhileSavingDoesNotDismissCoverOrRevealRewards()
    {
        ShopBoxManager manager = CreatePresentation();
        Begin(manager, ShopBoxGrade.Normal, manager.boxAnim, manager.tapitnow);
        Set(manager, "purchaseInProgress", true);
        manager.SkipBoxAnim();

        Assert.That(manager.tapitnow.activeSelf, Is.True);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);
        Assert.That(Get<bool>(manager, "presentationInProgress"), Is.True);
        Assert.That(Get<bool>(manager, "videoFinishedWhileSaving"), Is.True);
        Call(manager, "CompletePurchaseSave", Get<int>(manager, "presentationVersion"));
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.True);
    }

    [TestCase(ShopBoxGrade.Normal)]
    [TestCase(ShopBoxGrade.Epic)]
    public void FirstVideoFrameCanAppearWhilePurchaseIsSaving(ShopBoxGrade grade)
    {
        ShopBoxManager manager = CreatePresentation();
        RawImage video = grade == ShopBoxGrade.Epic ? manager.epicBoxAnim : manager.boxAnim;
        GameObject cover = grade == ShopBoxGrade.Epic ? manager.epicTapitnow : manager.tapitnow;
        Begin(manager, grade, video, cover);
        Set(manager, "purchaseInProgress", true);
        VideoPlayer player = Create<VideoPlayer>();
        Set(manager, "currentBoxVideoPlayer", player);

        Call(manager, "OnBoxVideoFrameReady", player, 0L);

        Assert.That(video.gameObject.activeSelf, Is.True);
        Assert.That(cover.activeSelf, Is.False);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);
        Assert.That(Get<bool>(manager, "purchaseInProgress"), Is.True);
    }

    [Test]
    public void VideoFinishedDuringSaveWaitsForSaveBeforeShowingRewards()
    {
        ShopBoxManager manager = CreatePresentation();
        Begin(manager, ShopBoxGrade.Normal, manager.boxAnim, manager.tapitnow);
        Set(manager, "purchaseInProgress", true);
        int version = Get<int>(manager, "presentationVersion");

        Call(manager, "OnBoxVideoFinished", (VideoPlayer)null);
        Call(manager, "OnBoxVideoFinished", (VideoPlayer)null);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);
        Assert.That(Get<bool>(manager, "videoFinishedWhileSaving"), Is.True);

        Call(manager, "CompletePurchaseSave", version);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.True);
        Assert.That(Get<bool>(manager, "presentationInProgress"), Is.False);
    }

    [Test]
    public void VideoTimeoutDuringSaveDefersRewardsAndStaleCompletionCannotRevealThem()
    {
        ShopBoxManager manager = CreatePresentation();
        Begin(manager, ShopBoxGrade.Epic, manager.epicBoxAnim, manager.epicTapitnow);
        Set(manager, "purchaseInProgress", true);
        Set(manager, "firstFrameDeadline", -1f);
        int version = Get<int>(manager, "presentationVersion");
        Call(manager, "LateUpdate");

        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);
        Assert.That(Get<bool>(manager, "videoFinishedWhileSaving"), Is.True);
        Call(manager, "ResetPresentation");
        Call(manager, "CompletePurchaseSave", version);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);
        Assert.That(Get<bool>(manager, "videoFinishedWhileSaving"), Is.False);
    }

    [Test]
    public void VideoFailureDuringSaveRevealsRewardsOnlyAfterSaveCompletes()
    {
        ShopBoxManager manager = CreatePresentation();
        Begin(manager, ShopBoxGrade.Epic, manager.epicBoxAnim, manager.epicTapitnow);
        Set(manager, "purchaseInProgress", true);
        Call(manager, "OnBoxVideoError", null, "Test decode failure");
        Assert.That(manager.epicTapitnow.activeSelf, Is.True);
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.False);

        Set(manager, "purchaseInProgress", false);
        Call(manager, "CompletePurchaseSave", Get<int>(manager, "presentationVersion"));
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.True);
        Assert.That(manager.epicTapitnow.activeSelf, Is.False);
    }

    [Test]
    public void FirstFrameTimeoutRevealsRewardsInsteadOfLeavingCoverStuck()
    {
        ShopBoxManager manager = CreatePresentation();
        Begin(manager, ShopBoxGrade.Normal, manager.boxAnim, manager.tapitnow);
        Set(manager, "firstFrameDeadline", -1f);
        Call(manager, "LateUpdate");
        Assert.That(manager.rewardPage.gameObject.activeSelf, Is.True);
        Assert.That(manager.tapitnow.activeSelf, Is.False);
    }

    [Test]
    public async Task LoadingSuppressionFlowsAcrossAwaitButDoesNotAffectOtherRequests()
    {
        PlayLoading loading = Create<PlayLoading>();
        loading.gameObject.SetActive(false);
        TaskCompletionSource<bool> release = new();
        TaskCompletionSource<bool> entered = new();

        async Task BoxSave()
        {
            using (PlayLoading.SuppressBackendRequestOverlay())
            {
                entered.SetResult(true);
                await release.Task;
                Assert.That(PlayLoading.BeginBackendRequest(), Is.Null);
                using (PlayLoading.SuppressBackendRequestOverlay())
                {
                    Assert.That(PlayLoading.BeginBackendRequest(), Is.Null);
                }
                Assert.That(PlayLoading.BeginBackendRequest(), Is.Null);
            }
        }

        Task save = BoxSave();
        await entered.Task;
        try
        {
            using (IDisposable request = PlayLoading.BeginBackendRequest())
            {
                Assert.That(request, Is.Not.Null);
                Assert.That(loading.gameObject.activeSelf, Is.True);
            }
        }
        finally
        {
            release.SetResult(true);
        }
        await save;
        using (IDisposable request = PlayLoading.BeginBackendRequest())
        {
            Assert.That(request, Is.Not.Null);
        }
    }

    private ShopBoxManager CreatePresentation()
    {
        ShopBoxManager manager = Create<ShopBoxManager>();
        manager.boxAnim = Create<RawImage>();
        manager.epicBoxAnim = Create<RawImage>();
        manager.tapitnow = Create<Button>().gameObject;
        manager.epicTapitnow = Create<Button>().gameObject;
        manager.rewardPage = Create<RewardPageColorSet>();
        return manager;
    }

    private static void Begin(ShopBoxManager manager, ShopBoxGrade grade, RawImage image, GameObject cover)
    {
        Call(manager, "PlayBoxAnimation", grade, image, null, cover);
    }

    private T Create<T>() where T : Component
    {
        GameObject go = new(typeof(T).Name, typeof(T));
        created.Add(go);
        return go.GetComponent<T>();
    }

    private static void Call(object target, string method, params object[] args)
        => target.GetType().GetMethod(method, PrivateInstance).Invoke(target, args);

    private static void Set(object target, string field, object value)
        => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);

    private static T Get<T>(object target, string field)
        => (T)target.GetType().GetField(field, PrivateInstance).GetValue(target);
}
#endif
