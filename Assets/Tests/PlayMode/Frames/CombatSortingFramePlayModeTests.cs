#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class CombatSortingFramePlayModeTests
{
    GameObject camera;
    [SetUp] public void SetUp()
    {
        camera = new GameObject("Combat sorting fixture camera", typeof(Camera));
        var window = Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>().FirstOrDefault(w => w.titleContent.text.Contains("Simulator"))
            ?? Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>().FirstOrDefault(w => w.titleContent.text == "Game");
        if (window != null) window.Focus();
    }
    [TearDown] public void TearDown() { if (camera != null) UnityEngine.Object.DestroyImmediate(camera); }
    [UnityTest]
    public IEnumerator SortingFollowsTargetsInTheSameFrameAndSurvivesPooling()
    {
        var type = Type.GetType("CombatSortingPlayModeValidation, Assembly-CSharp", true);
        IEnumerator run;
        try { run = (IEnumerator)type.GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, null); }
        catch (TargetInvocationException error) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        yield return run;
    }

    [UnityTest]
    public IEnumerator MixedHundredMonstersMatchLegacyScreenOrderEveryFrame()
    {
        camera.tag = "MainCamera";
        camera.transform.position = new Vector3(0f, 0f, -10f);
        var view = camera.GetComponent<Camera>();
        view.orthographic = true;
        view.orthographicSize = 6f;
        var type = Type.GetType("CombatSortingPlayModeValidation, Assembly-CSharp", true);
        var method = type.GetMethod("RunMixedMonsters", BindingFlags.Public | BindingFlags.Static);
        yield return (IEnumerator)method.Invoke(null, new object[] { view });
    }
}
#endif
