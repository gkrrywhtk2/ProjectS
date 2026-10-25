#if UNITY_INCLUDE_TESTS
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class PlayerProgressionPresentationPlayModeTests
{
    [Test]
    public async Task GrowthAnimationFinishesWhileCombatTimeIsPaused()
    {
        if (!Application.isPlaying) Assert.Ignore("Run this lifecycle test in Play Mode.");
        float originalScale = Time.timeScale;
        Time.timeScale = 0;
        var task = PlayerProgressionPresentation.PlayAsync(new PlayerProgressionReceipt
        {
            receiptId = "test-paused-growth", beforeLevel = 1, beforeExp = 90,
            afterLevel = 2, afterExp = 10, earnedExp = 20, appliedExp = 20
        });
        float deadline = Time.realtimeSinceStartup + 5;
        try
        {
            Assert.That(PlayerProgressionPresentation.IsPlaying, Is.True);
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) await Task.Yield();
            Assert.That(task.IsCompletedSuccessfully, Is.True, "Growth effects must not wait on scaled combat time.");
            Assert.That(PlayerProgressionPresentation.IsPlaying, Is.False);
        }
        finally
        {
            Time.timeScale = originalScale;
            var view = Object.FindFirstObjectByType<PlayerProgressionPresentation>(FindObjectsInactive.Include);
            if (view != null) Object.DestroyImmediate(view.gameObject);
        }
    }

    [Test]
    public void UnlockCardsAreUniqueOrderedAndNeverContainSkills()
    {
        CollectionAssert.AreEqual(new[] { "daily_gold", "daily_gem", "season_boss" },
            PlayerProgressionPresentation.OrderedContentIds(new[] { "season_boss", "daily_gold", "daily_gold", "skill_9", "daily_gem" }));
    }
}
#endif
