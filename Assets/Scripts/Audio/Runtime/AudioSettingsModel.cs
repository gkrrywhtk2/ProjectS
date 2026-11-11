using System;
using UnityEngine;

namespace ProjectS.Audio
{
    /// <summary>Device preferences. Saving is explicit and never performed by a playback request.</summary>
    public sealed class AudioSettingsModel
    {
        const string Prefix = "ProjectS.Audio.v1.";
        float musicVolume, sfxVolume;
        bool musicEnabled, sfxEnabled, dirty;
        readonly bool persistent;
        public event Action Changed;
        public float MusicVolume => musicVolume;
        public float SfxVolume => sfxVolume;
        public bool MusicEnabled => musicEnabled;
        public bool SfxEnabled => sfxEnabled;
        public float MusicGain => musicEnabled ? musicVolume : 0;
        public float SfxGain => sfxEnabled ? sfxVolume : 0;

        public AudioSettingsModel(bool persistent = true)
        {
            this.persistent = persistent;
            musicVolume = persistent ? FiniteVolume(PlayerPrefs.GetFloat(Prefix + "Music", 1)) : 1;
            sfxVolume = persistent ? FiniteVolume(PlayerPrefs.GetFloat(Prefix + "Sfx", 1)) : 1;
            musicEnabled = !persistent || PlayerPrefs.GetInt(Prefix + "MusicOn", 1) != 0;
            sfxEnabled = !persistent || PlayerPrefs.GetInt(Prefix + "SfxOn", 1) != 0;
        }
        public void SetMusicVolume(float value) { value = FiniteVolume(value); if (musicVolume == value) return; musicVolume = value; Notify(); }
        public void SetSfxVolume(float value) { value = FiniteVolume(value); if (sfxVolume == value) return; sfxVolume = value; Notify(); }
        public void SetMusicEnabled(bool value) { if (musicEnabled == value) return; musicEnabled = value; Notify(); }
        public void SetSfxEnabled(bool value) { if (sfxEnabled == value) return; sfxEnabled = value; Notify(); }
        static float FiniteVolume(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0 : Mathf.Clamp01(value);
        void Notify() { dirty = true; Changed?.Invoke(); }
        public void Save()
        {
            if (!persistent || !dirty) return;
            PlayerPrefs.SetFloat(Prefix + "Music", musicVolume); PlayerPrefs.SetFloat(Prefix + "Sfx", sfxVolume);
            PlayerPrefs.SetInt(Prefix + "MusicOn", musicEnabled ? 1 : 0); PlayerPrefs.SetInt(Prefix + "SfxOn", sfxEnabled ? 1 : 0);
            PlayerPrefs.Save(); dirty = false;
        }
    }
}
