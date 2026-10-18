using DG.Tweening;
using UnityEngine;

/// <summary>Reveals the normal stage's hero and rune panel when its menu opens.</summary>
[DisallowMultipleComponent]
public sealed class StageLoadoutEntrance : MonoBehaviour
{
    [SerializeField] RectTransform loadoutPanel;
    [SerializeField, Min(0f)] float delay = 0.21f;
    [SerializeField, Min(0.01f)] float duration = 0.42f;
    [SerializeField, Min(0f)] float riseDistance = 34f;

    CanvasGroup panelGroup;
    Vector2 originalPosition;
    float originalAlpha;
    bool hasCapturedState;
    Tween entranceTween;

    void OnEnable()
    {
        if (loadoutPanel == null) return;
        StopAndRestore();
        if (panelGroup == null)
        {
            panelGroup = loadoutPanel.GetComponent<CanvasGroup>();
            // Unity's missing-component objects require its overloaded null check.
            if (panelGroup == null)
                panelGroup = loadoutPanel.gameObject.AddComponent<CanvasGroup>();
        }

        originalPosition = loadoutPanel.anchoredPosition;
        originalAlpha = panelGroup.alpha;
        hasCapturedState = true;
        RenderEntrance(0f);
        entranceTween = DOVirtual.Float(0f, 1f, duration, RenderEntrance)
            .SetDelay(delay).SetEase(Ease.OutCubic).SetUpdate(true)
            .SetRecyclable(false)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable);
    }

    void OnDisable() => StopAndRestore();
    void OnDestroy() => StopAndRestore();

    void RenderEntrance(float progress)
    {
        loadoutPanel.anchoredPosition = originalPosition + Vector2.down * (riseDistance * (1f - progress));
        panelGroup.alpha = originalAlpha * progress;
    }

    void StopAndRestore()
    {
        entranceTween?.Kill();
        entranceTween = null;
        if (!hasCapturedState) return;
        if (loadoutPanel != null) loadoutPanel.anchoredPosition = originalPosition;
        if (panelGroup != null) panelGroup.alpha = originalAlpha;
        hasCapturedState = false;
    }
}
