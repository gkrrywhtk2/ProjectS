using UnityEngine;
using UnityEngine.EventSystems;

public class AimDragPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [SerializeField] RectTransform padRect;
    [SerializeField] PlayerAimController playerAim;
    [SerializeField] float dragSensitivity = 1f;
    [SerializeField] float deadZone = 0.0025f;

    bool isDragging;
    float inversePadWidth;
    float canvasScaleFactor = 1f;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        CacheReferences();
    }

    void OnRectTransformDimensionsChange()
    {
        CachePadWidth();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isDragging = true;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging || playerAim == null || inversePadWidth <= 0f)
        {
            return;
        }

        float scaledDeltaX = eventData.delta.x / canvasScaleFactor;
        float normalizedDelta = scaledDeltaX * inversePadWidth * dragSensitivity;
        if (Mathf.Abs(normalizedDelta) < deadZone)
        {
            return;
        }

        playerAim.AddNormalizedAimDelta(normalizedDelta);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isDragging = false;
    }

    void CacheReferences()
    {
        if (padRect == null)
        {
            padRect = transform as RectTransform;
        }

        Canvas parentCanvas = padRect != null ? padRect.GetComponentInParent<Canvas>() : null;
        canvasScaleFactor = parentCanvas != null ? Mathf.Max(parentCanvas.scaleFactor, 0.0001f) : 1f;
        CachePadWidth();
    }

    void CachePadWidth()
    {
        if (padRect == null)
        {
            inversePadWidth = 0f;
            return;
        }

        float width = padRect.rect.width;
        inversePadWidth = width > 0f ? 1f / width : 0f;
    }
}
