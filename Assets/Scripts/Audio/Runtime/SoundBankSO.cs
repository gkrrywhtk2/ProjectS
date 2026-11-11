using System;
using UnityEngine;

namespace ProjectS.Audio
{
    [Serializable]
    public sealed class SoundCueDefinition
    {
        public SoundId id;
        public string displayName;
        [TextArea] public string notes;
        public bool enabled = true;
        [Tooltip("Explicitly silent cues do not require a clip.")] public bool intentionallySilent;
        public SoundGroup group = SoundGroup.UI;
        public SoundFamily family;
        public AudioContext allowedContexts = AudioContext.All;
        public AudioClip[] clips = Array.Empty<AudioClip>();
        [Range(0f, 1f)] public float gain = .4f;
        [Range(.25f, 2f)] public float pitchMin = 1f;
        [Range(.25f, 2f)] public float pitchMax = 1f;
        [Min(0f)] public float cooldownSeconds = .06f;
        [Range(1, 8)] public int maxConcurrent = 2;
        [Range(0, 256)] public int priority = 64;
        public bool loop;
        internal SoundCueDefinition Snapshot()
        {
            var copy = (SoundCueDefinition)MemberwiseClone();
            copy.clips = clips == null ? Array.Empty<AudioClip>() : (AudioClip[])clips.Clone();
            return copy;
        }
    }

    [CreateAssetMenu(menuName = "ProjectS/Audio/Sound Bank")]
    public sealed class SoundBankSO : ScriptableObject
    {
        [Tooltip("Keep only selected clips here. The full source library belongs in the editor browser.")]
        public SoundCueDefinition[] cues = Array.Empty<SoundCueDefinition>();
        public bool loadOnStartup;
        public AudioContext activeContexts = AudioContext.Entry | AudioContext.Playing | AudioContext.Paused | AudioContext.Result;
        [TextArea] public string notes;
    }
}
