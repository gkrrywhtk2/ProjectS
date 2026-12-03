using ProjectS.Audio;
using UnityEngine;

/// <summary>Connects the authored pause controls to device preferences.</summary>
public sealed class PauseSettingsBinder : MonoBehaviour
{
    [SerializeField] SettingToggle sfx, music, autoAim;
    [SerializeField] PlayerAimController aim;
    AudioSettingsModel audioSettings;

    void OnEnable()
    {
        audioSettings = GameAudioService.Instance?.Settings;
        if (audioSettings != null) audioSettings.Changed += RefreshAudio;
        if (sfx != null && sfx.toggleButton != null) sfx.toggleButton.interactable = audioSettings != null;
        if (music != null && music.toggleButton != null) music.toggleButton.interactable = audioSettings != null;
        if (autoAim != null && autoAim.toggleButton != null) autoAim.toggleButton.interactable = aim != null;
        if (sfx != null) sfx.OnValueChanged.AddListener(SetSfx);
        if (music != null) music.OnValueChanged.AddListener(SetMusic);
        if (autoAim != null) autoAim.OnValueChanged.AddListener(SetAim);
        RefreshAudio();
        if (autoAim != null && aim != null) autoAim.SetStateWithoutNotify(aim.UserAutoAimEnabled);
    }

    void OnDisable()
    {
        if (sfx != null) sfx.OnValueChanged.RemoveListener(SetSfx);
        if (music != null) music.OnValueChanged.RemoveListener(SetMusic);
        if (autoAim != null) autoAim.OnValueChanged.RemoveListener(SetAim);
        if (audioSettings != null) { audioSettings.Changed -= RefreshAudio; audioSettings.Save(); }
        audioSettings = null;
    }

    void RefreshAudio()
    {
        if (audioSettings == null) return;
        if (sfx != null) sfx.SetStateWithoutNotify(audioSettings.SfxEnabled);
        if (music != null) music.SetStateWithoutNotify(audioSettings.MusicEnabled);
    }

    void SetSfx(bool value) { if (audioSettings != null) { audioSettings.SetSfxEnabled(value); audioSettings.Save(); } }
    void SetMusic(bool value) { if (audioSettings != null) { audioSettings.SetMusicEnabled(value); audioSettings.Save(); } }
    void SetAim(bool value) { if (aim != null) aim.SetUserAutoAimEnabled(value); }
}
