using ProjectS.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Attach to existing settings panels and assign controls; text and layout are untouched.</summary>
[DisallowMultipleComponent]
public sealed class AudioSettingsBinder : MonoBehaviour, IEndDragHandler
{
    [SerializeField] Slider musicVolume, sfxVolume;
    [SerializeField] Toggle musicEnabled, sfxEnabled;
    AudioSettingsModel model;
    void OnEnable()
    {
        model = GameAudioService.Instance?.Settings;
        if (model == null) return;
        model.Changed += Refresh;
        if (musicVolume != null) musicVolume.onValueChanged.AddListener(MusicVolumeChanged);
        if (sfxVolume != null) sfxVolume.onValueChanged.AddListener(SfxVolumeChanged);
        if (musicEnabled != null) musicEnabled.onValueChanged.AddListener(MusicEnabledChanged);
        if (sfxEnabled != null) sfxEnabled.onValueChanged.AddListener(SfxEnabledChanged);
        Refresh();
    }
    void OnDisable()
    {
        if (model != null) { model.Changed -= Refresh; model.Save(); }
        if (musicVolume != null) musicVolume.onValueChanged.RemoveListener(MusicVolumeChanged);
        if (sfxVolume != null) sfxVolume.onValueChanged.RemoveListener(SfxVolumeChanged);
        if (musicEnabled != null) musicEnabled.onValueChanged.RemoveListener(MusicEnabledChanged);
        if (sfxEnabled != null) sfxEnabled.onValueChanged.RemoveListener(SfxEnabledChanged);
        model = null;
    }
    void Refresh()
    {
        if (musicVolume != null) musicVolume.SetValueWithoutNotify(model.MusicVolume);
        if (sfxVolume != null) sfxVolume.SetValueWithoutNotify(model.SfxVolume);
        if (musicEnabled != null) musicEnabled.SetIsOnWithoutNotify(model.MusicEnabled);
        if (sfxEnabled != null) sfxEnabled.SetIsOnWithoutNotify(model.SfxEnabled);
    }
    void MusicVolumeChanged(float value) => model.SetMusicVolume(value);
    void SfxVolumeChanged(float value) => model.SetSfxVolume(value);
    void MusicEnabledChanged(bool value) => model.SetMusicEnabled(value);
    void SfxEnabledChanged(bool value) => model.SetSfxEnabled(value);
    public void Commit() => model?.Save();
    public void OnEndDrag(PointerEventData eventData) => Commit();
}
