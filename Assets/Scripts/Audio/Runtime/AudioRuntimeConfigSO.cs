using System;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectS.Audio
{
    [CreateAssetMenu(menuName = "ProjectS/Audio/Runtime Configuration")]
    public sealed class AudioRuntimeConfigSO : ScriptableObject
    {
        public SoundBankSO[] banks = Array.Empty<SoundBankSO>();
        public AudioMixer mixer;
        public AudioMixerGroup musicOutput, uiOutput, importantOutput, combatOutput;
        [Min(1f)] public float combatStartsPerSecond = 16;
        [Range(1, 3)] public int combatBurst = 3;
        [Range(.02f, 5f)] public float musicCrossfadeSeconds = .5f;
        [Range(0f, 1f)] public float pausedMusicGain = .35f;
        // Preserved for existing serialized configurations; result music is stopped.
        [HideInInspector, Range(0f, 1f)] public float resultMusicGain = .4f;

        public AudioMixerGroup Output(SoundGroup group) => group == SoundGroup.Music ? musicOutput
            : group == SoundGroup.UI ? uiOutput : group == SoundGroup.Important ? importantOutput : combatOutput;
    }
}
