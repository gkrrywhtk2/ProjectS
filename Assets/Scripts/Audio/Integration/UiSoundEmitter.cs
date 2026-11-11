using ProjectS.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Explicit input feedback. Programmatic Button.onClick.Invoke and data refreshes stay silent.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Button))]
public sealed class UiSoundEmitter : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, ISubmitHandler
{
    [SerializeField] SoundId sound = SoundId.UiConfirm;
    Button button;
    bool pressed, wasInteractable;
    public SoundId Sound => sound;
    void Awake() => button = GetComponent<Button>();
    public static UiSoundEmitter Bind(Button target, SoundId id = SoundId.UiConfirm)
    {
        if (target == null) return null;
        var emitter = target.GetComponent<UiSoundEmitter>();
        if (emitter == null) emitter = target.gameObject.AddComponent<UiSoundEmitter>();
        emitter.sound = id; emitter.button = target; return emitter;
    }
    public void OnPointerDown(PointerEventData data)
    {
        pressed = data.button == PointerEventData.InputButton.Left && button != null && button.enabled;
        wasInteractable = button != null && button.enabled && button.IsInteractable();
    }
    public void OnPointerClick(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left) return;
        if (pressed) { bool accepted = wasInteractable; pressed = false; UiAudioFeedback.Input(accepted ? sound : SoundId.UiDenied); }
        else Play();
    }
    public void OnSubmit(BaseEventData data) => Play();
    public void Play()
    {
        if (button == null) button = GetComponent<Button>();
        if (button.enabled && button.IsInteractable()) UiAudioFeedback.Input(sound);
    }
}
