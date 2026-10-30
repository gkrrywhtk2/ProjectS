using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Animates the arrow artwork while its enlarged touch target stays still.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class StageNavigationButtonMotion : MonoBehaviour
{
    [SerializeField] private RectTransform visualRoot;
    [SerializeField, Min(1f)] private float peakScale = 1.1f;
    [SerializeField, Min(0.01f)] private float growDuration = 0.4f;
    [SerializeField, Min(0.01f)] private float returnDuration = 0.55f;
    [SerializeField, Min(0f)] private float restDuration = 0.65f;

    private Vector3 originalScale;
    private Sequence pulse;

    private void Awake()
    {
        if (visualRoot != null)
            originalScale = visualRoot.localScale;
    }

    private void OnEnable()
    {
        if (visualRoot == null)
            return;

        StopPulse();
        pulse = DOTween.Sequence()
            .Append(visualRoot.DOScale(originalScale * peakScale, growDuration)
                .SetEase(Ease.InOutSine))
            .Append(visualRoot.DOScale(originalScale, returnDuration)
                .SetEase(Ease.InOutSine))
            .AppendInterval(restDuration)
            .SetLoops(-1, LoopType.Restart)
            .SetUpdate(true)
            .SetRecyclable(false);
    }

    private void OnDisable()
    {
        StopPulse();
    }

    private void OnDestroy()
    {
        StopPulse();
    }

    private void StopPulse()
    {
        pulse?.Kill();
        pulse = null;
        if (visualRoot != null)
            visualRoot.localScale = originalScale;
    }
}
