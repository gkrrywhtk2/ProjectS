using UnityEngine;

namespace ProjectS.Audio
{
    /// <summary>Flush after input, transaction callbacks and view LateUpdates have selected one feedback cue.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(30000)]
    public sealed class UiAudioFeedbackFlush : MonoBehaviour
    {
        GameAudioService service;
        void Awake() => service = GetComponent<GameAudioService>();
        void LateUpdate() { if (service != null && service.IsInitialized) service.FlushUiFeedback(); }
    }
}
