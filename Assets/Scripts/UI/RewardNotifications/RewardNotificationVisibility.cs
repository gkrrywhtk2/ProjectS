using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Uses the UI's actual input order, without a list of screen or popup types.</summary>
public static class RewardNotificationVisibility
{
    static readonly List<RaycastResult> hits = new();
    static readonly Vector2[] probes = { new(.5f, .5f), new(.5f, .85f), new(.5f, .15f) };
    static EventSystem eventSystem;
    static PointerEventData pointer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { hits.Clear(); eventSystem = null; pointer = null; }

    public static bool IsUnoccluded(RectTransform target)
    {
        if (target == null || !target.gameObject.activeInHierarchy || EventSystem.current == null) return false;
        Canvas canvas = target.GetComponentInParent<Canvas>();
        if (canvas == null || !canvas.isActiveAndEnabled) return false;
        if (eventSystem != EventSystem.current || pointer == null)
        {
            eventSystem = EventSystem.current;
            pointer = new PointerEventData(eventSystem);
        }
        Canvas root = canvas.rootCanvas;
        Camera camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        Rect rect = target.rect;
        // Several interior points retain badges on partially visible scroll cards.
        // The badge's own offset may overlap a neighbouring tab, so probe its owner.
        foreach (Vector2 probe in probes)
        {
            Vector2 point = rect.min + Vector2.Scale(rect.size, probe);
            pointer.position = RectTransformUtility.WorldToScreenPoint(camera, target.TransformPoint(point));
            hits.Clear();
            eventSystem.RaycastAll(pointer, hits);
            foreach (RaycastResult hit in hits)
            {
                if (!(hit.module is GraphicRaycaster) || hit.gameObject == null) continue;
                if (hit.gameObject.transform.IsChildOf(target)) return true;
                break;
            }
        }
        return false;
    }
}
