using ProjectS.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(Toggle))]
public sealed class UiToggleSoundEmitter : MonoBehaviour, IPointerClickHandler, ISubmitHandler
{
    Toggle toggle;
    void Awake() => toggle = GetComponent<Toggle>();
    public void OnPointerClick(PointerEventData data) { if (data.button == PointerEventData.InputButton.Left) Play(); }
    public void OnSubmit(BaseEventData data) => Play();
    void Play() { if (toggle != null && toggle.enabled && toggle.IsInteractable()) UiAudioFeedback.Input(SoundId.UiToggle); }
}
