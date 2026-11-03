using UnityEngine;
using UnityEngine.EventSystems;

public class AimDragPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [SerializeField] PlayerAimController playerAim;

    bool isDragging;
    public bool InputAllowed { get; set; } = true;
    public event System.Action PointerPressed;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!isActiveAndEnabled || !InputAllowed || StartupInputGuard.Current != null) return;
        isDragging = true;
        PointerPressed?.Invoke();
        UpdateAim(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging || !InputAllowed)
        {
            return;
        }

        UpdateAim(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isDragging = false;
    }

    void OnDisable() { isDragging = false; }

    void UpdateAim(PointerEventData eventData)
    {
        if (playerAim == null || eventData == null)
        {
            return;
        }

        Camera eventCamera = eventData.pressEventCamera != null ? eventData.pressEventCamera : eventData.enterEventCamera;
        playerAim.SetAimFromScreenPosition(eventData.position, eventCamera);
    }
}
