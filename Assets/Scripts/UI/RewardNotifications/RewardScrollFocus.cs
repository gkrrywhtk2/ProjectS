using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>One reveal on entry. Touch/drag cancels it and never gets fought by another tween.</summary>
public sealed class RewardScrollFocus : MonoBehaviour, IBeginDragHandler, IPointerDownHandler
{
    Coroutine routine;
    public static void Reveal(ScrollRect scroll, RectTransform target)
    {
        if (scroll == null || target == null || !scroll.isActiveAndEnabled || RewardRedDot.ReduceMotion) return;
        var owner = scroll.GetComponent<RewardScrollFocus>();
        if (owner == null) owner = scroll.gameObject.AddComponent<RewardScrollFocus>();
        owner.Cancel();
        owner.routine = owner.StartCoroutine(owner.Move(scroll, target));
    }
    IEnumerator Move(ScrollRect scroll, RectTransform target)
    {
        yield return null;
        if (scroll == null || target == null || !target.gameObject.activeInHierarchy) yield break;
        Canvas.ForceUpdateCanvases();
        RectTransform viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
        Bounds item = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, target);
        Rect bounds = viewport.rect;
        if (item.min.y >= bounds.yMin && item.max.y <= bounds.yMax) yield break;
        float hidden = scroll.content.rect.height - viewport.rect.height;
        if (hidden <= 0) yield break;
        float from = scroll.verticalNormalizedPosition;
        float to = Mathf.Clamp01(from + (item.max.y - bounds.yMax) / hidden);
        float elapsed = 0;
        while (elapsed < .3f)
        {
            elapsed += Time.unscaledDeltaTime;
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = Mathf.SmoothStep(from, to, elapsed / .3f);
            yield return null;
        }
        routine = null;
    }
    public void OnBeginDrag(PointerEventData _) => Cancel();
    public void OnPointerDown(PointerEventData _) => Cancel();
    void OnDisable() => Cancel();
    public void Cancel() { if (routine != null) StopCoroutine(routine); routine = null; }
}
