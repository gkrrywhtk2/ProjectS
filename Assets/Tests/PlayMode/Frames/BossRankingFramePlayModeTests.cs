#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BossRankingFramePlayModeTests
{
    [UnityTest]
    public IEnumerator RankingSkillsSurviveLocaleChangesScrollingReopeningAndSceneMove()
    {
        Assert.That(Application.isPlaying, Is.True);
        var type = Type.GetType("BossRankingRowSkillsTests, Assembly-CSharp-Editor", true);
        yield return (IEnumerator)type.GetMethod("VerifyPlayerLoop", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
}
#endif
