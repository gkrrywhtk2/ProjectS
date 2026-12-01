using UnityEngine;

/// <summary>Pins the in-game frame rate to 60 FPS for the Main scene.</summary>
[DefaultExecutionOrder(-30000)]
public sealed class FrameManager : MonoBehaviour
{
    public const int TargetFrameRate = 60;

    void Awake() => Apply();

    // Some Android devices reset the frame rate after the app returns from the background.
    void OnApplicationFocus(bool hasFocus) { if (hasFocus) Apply(); }

    static void Apply()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;
    }
}
