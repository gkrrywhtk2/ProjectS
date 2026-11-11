using ProjectS.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Audition a setting once when user input finishes; binding and refresh remain silent.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Slider))]
public sealed class UiSliderSoundEmitter : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IMoveHandler, IDeselectHandler
{
    Slider slider;
    float previous;
    void Awake() => slider = GetComponent<Slider>();
    void OnEnable() { if (slider != null) previous = slider.value; }
    public void OnPointerDown(PointerEventData data) { if (slider != null) previous = slider.value; }
    public void OnPointerUp(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left && slider != null && slider.enabled && slider.IsInteractable())
        { previous = slider.value; UiAudioFeedback.Input(SoundId.UiToggle); }
        GameAudioService.Instance?.Settings?.Save();
    }
    public void OnSelect(BaseEventData data) { if (slider != null) previous = slider.value; }
    public void OnMove(AxisEventData data) => Feedback();
    public void OnDeselect(BaseEventData data) => GameAudioService.Instance?.Settings?.Save();
    void Feedback()
    {
        if (slider == null || !slider.enabled || !slider.IsInteractable() || slider.value == previous) return;
        previous = slider.value;
        UiAudioFeedback.Input(SoundId.UiToggle);
    }
}
