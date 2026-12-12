#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// A real Play Mode test assembly. Reflection bridges the project's predefined
// Assembly-CSharp fixtures without adding test-runner references to game code.
public sealed class ProjectSTypographyFramePlayModeTests
{
    [UnityTest] public IEnumerator InitialLocalizedLabelRecoversWhenItsLocalizerIsDisabledDuringLoad()
    {
        var helper = Type.GetType("ProjectSAdditionalLanguageCapture, Assembly-CSharp-Editor", true);
        yield return (IEnumerator)helper.GetMethod("VerifyInitialLabelRecovery", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }

    [UnityTest] public IEnumerator InitialLocalizedLabelRecoversWhenItsLoadOperationReportsFailure()
    {
        var helper = Type.GetType("ProjectSAdditionalLanguageCapture, Assembly-CSharp-Editor", true);
        yield return (IEnumerator)helper.GetMethod("VerifyInitialLabelLoadFailure", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }

    [UnityTest] public IEnumerator HiddenSettingsKeepThePreviousFontUntilTheNewStringArrives()
    {
        var helper = Type.GetType("ProjectSAdditionalLanguageCapture, Assembly-CSharp-Editor", true);
        yield return (IEnumerator)helper.GetMethod("VerifyHiddenLocaleReactivation", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }

    [UnityTest] public IEnumerator ElevenLocalePickerCallbacksAndRoundTrips()
    {
        var helper = System.Type.GetType("ProjectSAdditionalLanguageCapture, Assembly-CSharp-Editor");
        NUnit.Framework.Assert.That(helper, NUnit.Framework.Is.Not.Null);
        yield return (IEnumerator)helper.GetMethod("VerifyElevenLocaleRuntimeRoundTrips", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
    [UnityTest] public IEnumerator CodeMailFollowsActualLocaleCallbacks()
    {
        var helper = Type.GetType("ProjectSAdditionalLanguageCapture, Assembly-CSharp-Editor", true);
        yield return (IEnumerator)helper.GetMethod("VerifyCodeMailLocaleCallbacks", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
    [UnityTest] public IEnumerator FiveLocalePickerCallbacksAndRoundTrips()
    {
        var fixture = Fixture("KoreanTypographyLifecyclePlayModeTests");
        try
        {
            var helper = Type.GetType("ProjectSPortugueseValidation, Assembly-CSharp-Editor", true);
            yield return (IEnumerator)helper.GetMethod("VerifyRuntimeRoundTrips", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        finally { Call(fixture, "TearDown"); }
    }
    GameObject cameraObject;
    [SetUp] public void SetUp()
    {
        Assert.That(Application.isPlaying, Is.True);
        cameraObject = new GameObject("Typography frame camera", typeof(Camera));
        var camera = cameraObject.GetComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.08f, .09f, .14f); camera.depth = -100;
        var window = Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()
            .FirstOrDefault(w => w.titleContent.text.Contains("Simulator"))
            ?? Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>().FirstOrDefault(w => w.titleContent.text == "Game");
        if (window != null) window.Focus();
    }
    [TearDown] public void TearDown() { if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject); }
    static object Fixture(string name)
    {
        var type = Type.GetType(name + ", Assembly-CSharp", true);
        var fixture = Activator.CreateInstance(type); Call(fixture, "SetUp"); return fixture;
    }
    static object Call(object target, string name)
    {
        try { return target.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance).Invoke(target, null); }
        catch (TargetInvocationException error) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    [UnityTest] public IEnumerator ActualStartupLocaleCallbacks()
    {
        var localization = Fixture("KoreanTypographyLifecyclePlayModeTests");
        var fixture = Fixture("BackendStartupLoadingPlayModeTests");
        try { yield return (IEnumerator)Call(fixture, "KnownProgressAndFailureFollowLocaleWithoutRestartingTheAttempt"); }
        finally { Call(fixture, "TearDown"); Call(localization, "TearDown"); }
    }
    [UnityTest] public IEnumerator HeroGemPurchaseFollowsLocaleWhileOpenAndOnReopen()
    {
        var fixture = Fixture("KoreanTypographyLifecyclePlayModeTests");
        try { yield return (IEnumerator)Call(fixture, "HeroPurchaseLocaleRoundTrip"); }
        finally { Call(fixture, "TearDown"); }
    }
    [UnityTest] public IEnumerator ActualSettingsHelpLocaleCallbacks()
    {
        var fixture = Fixture("KoreanTypographyLifecyclePlayModeTests");
        try
        {
            var helper = Type.GetType("ProjectSRegressionFailureValidation, Assembly-CSharp-Editor", true);
            yield return (IEnumerator)helper.GetMethod("VerifySettingsHelpRuntimeCallbacks", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        finally { Call(fixture, "TearDown"); }
    }
    [UnityTest] public IEnumerator ActualSimulatorSafeArea()
    {
        var fixture = Fixture("KoreanTypographyLifecyclePlayModeTests");
        try { yield return (IEnumerator)Call(fixture, "DeviceSimulatorKeepsLoadingInsideItsSafeAreaAcrossLocales"); }
        finally { Call(fixture, "TearDown"); }
    }
    [UnityTest] public IEnumerator ActualRuneInventorySimulator()
    {
        var fixture = Fixture("KoreanTypographyLifecyclePlayModeTests");
        try
        {
            var helper = Type.GetType("ProjectSKoreanTypographyValidation, Assembly-CSharp-Editor", true);
            yield return (IEnumerator)helper.GetMethod("CaptureRuneInventoryPlayerScreens", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        finally { Call(fixture, "TearDown"); }
    }
}
#endif
