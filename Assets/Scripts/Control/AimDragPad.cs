using UnityEngine;
using UnityEngine.EventSystems;

public class AimDragPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [SerializeField] PlayerAimController playerAim;

    bool isDragging;

    public void OnPointerDown(PointerEventData eventData)
    {
        isDragging = true;
        UpdateAim(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging)
        {
            return;
        }

        UpdateAim(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isDragging = false;
    }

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
