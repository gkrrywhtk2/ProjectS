#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class ServerNoticeVisualFrameTests
{
    [UnityTest]
    public IEnumerator CapturesLocalizedNoticeScreens()
    {
        var fixture = Type.GetType("ServerNoticeVisualFixture, Assembly-CSharp", true);
        yield return (IEnumerator)fixture.GetMethod("CaptureActualNoticePrefabWithLocalizedMessages", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
}
#endif
