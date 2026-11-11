using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Receives taps on a disabled button or its lock overlay without enabling its action.</summary>
[DisallowMultipleComponent]
public sealed class DisabledButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
{
    Button button;
    Action clicked;
    bool pressedWhileDisabled;

    public static void Bind(GameObject target, Button guardedButton, Action callback)
    {
        if (target == null || guardedButton == null) return;
        var feedback = target.GetComponent<DisabledButtonFeedback>();
        if (feedback == null) feedback = target.AddComponent<DisabledButtonFeedback>();
        feedback.button = guardedButton;
        feedback.clicked = callback;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        pressedWhileDisabled = eventData.button == PointerEventData.InputButton.Left
            && button != null && button.isActiveAndEnabled && !button.IsInteractable();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        bool shouldNotify = pressedWhileDisabled;
        pressedWhileDisabled = false;
        if (shouldNotify && eventData.button == PointerEventData.InputButton.Left
            && button != null && button.isActiveAndEnabled && !button.IsInteractable())
        { UiAudioFeedback.Denied(); clicked?.Invoke(); }
    }

    void OnDisable() => pressedWhileDisabled = false;
}
