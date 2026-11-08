#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class HeroLoadingFramePlayModeTests
{
    [UnityTest]
    public IEnumerator SelectedHeroLoadingUsesRealFramesAndSurvivesReuse()
    {
        Assert.That(Application.isPlaying, Is.True);
        var window = Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()
            .FirstOrDefault(w => w.titleContent.text.Contains("Simulator") || w.titleContent.text == "Game");
        if (window != null) window.Focus();
        var fixture = Type.GetType("HeroLoadingFrameValidation, Assembly-CSharp", true);
        yield return (IEnumerator)fixture.GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
}
#endif
