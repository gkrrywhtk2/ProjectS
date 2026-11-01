#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class DamageTextFramePlayModeTests
{
    [UnityTest]
    public IEnumerator DamagePoolAnimationsAndLocaleRoundTrips()
    {
        var type = Type.GetType("DamageTextPlayModeValidation, Assembly-CSharp", true);
        IEnumerator run;
        try { run = (IEnumerator)type.GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, null); }
        catch (TargetInvocationException error) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        yield return run;
    }
}
#endif
