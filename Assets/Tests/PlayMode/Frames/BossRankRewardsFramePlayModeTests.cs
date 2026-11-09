#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BossRankRewardsFramePlayModeTests
{
    [UnityTest]
    public IEnumerator RewardRanksKeepAuthoredFontsThroughLocaleChangesReopeningAndTableEdits()
    {
        Assert.That(Application.isPlaying, Is.True);
        var type = Type.GetType("BossRankRewardsTests, Assembly-CSharp-Editor", true);
        yield return (IEnumerator)type.GetMethod("VerifyPlayerLoop", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
}
#endif
