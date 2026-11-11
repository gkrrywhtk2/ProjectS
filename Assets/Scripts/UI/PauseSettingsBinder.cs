using ProjectS.Audio;
using UnityEngine;

/// <summary>Connects the authored pause controls to device preferences.</summary>
public sealed class PauseSettingsBinder : MonoBehaviour
{
    [SerializeField] SettingToggle sfx, music, autoAim;
    [SerializeField] PlayerAimController aim;
    AudioSettingsModel audio;

    void OnEnable()
    {
        audio = GameAudioService.Instance?.Settings;
        if (audio != null) audio.Changed += RefreshAudio;
        if (sfx != null && sfx.toggleButton != null) sfx.toggleButton.interactable = audio != null;
        if (music != null && music.toggleButton != null) music.toggleButton.interactable = audio != null;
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
        if (audio != null) { audio.Changed -= RefreshAudio; audio.Save(); }
        audio = null;
    }

    void RefreshAudio()
    {
        if (audio == null) return;
        if (sfx != null) sfx.SetStateWithoutNotify(audio.SfxEnabled);
        if (music != null) music.SetStateWithoutNotify(audio.MusicEnabled);
    }

    void SetSfx(bool value) { if (audio != null) { audio.SetSfxEnabled(value); audio.Save(); } }
    void SetMusic(bool value) { if (audio != null) { audio.SetMusicEnabled(value); audio.Save(); } }
    void SetAim(bool value) { if (aim != null) aim.SetUserAutoAimEnabled(value); }
}
