using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectS.Audio
{
    public sealed class AudioBankLease : IDisposable
    {
        GameAudioService owner;
        readonly int index;
        internal AudioBankLease(GameAudioService owner, int index) { this.owner = owner; this.index = index; }
        public bool IsReady => owner != null && owner.IsBankReady(index);
        public bool HasFailed => owner == null || owner.HasBankFailed(index);
        public void Dispose() { var target = owner; owner = null; if (target != null) target.ReleaseBank(index); }
    }

    // All dictionaries and clip lists are built once; only bank boundary operations mutate reference counts.
    internal sealed class AudioBankRegistry
    {
        sealed class ClipState { public AudioClip Clip; public int References; public bool OwnedLoad; }
        readonly ClipState[] clips;
        readonly int[][] bankClips;
        readonly int[] references;

        internal AudioBankRegistry(SoundBankSO[] banks)
        {
            references = new int[banks.Length]; bankClips = new int[banks.Length][];
            var indices = new Dictionary<AudioClip, int>(); var states = new List<ClipState>();
            for (int bank = 0; bank < banks.Length; bank++)
            {
                var unique = new HashSet<int>();
                foreach (var cue in banks[bank].cues)
                {
                    if (cue == null || !cue.enabled || cue.intentionallySilent || cue.clips == null) continue;
                    foreach (var clip in cue.clips)
                    {
                        if (clip == null) continue;
                        if (!indices.TryGetValue(clip, out int index))
                        { index = states.Count; indices.Add(clip, index); states.Add(new ClipState { Clip = clip }); }
                        unique.Add(index);
                    }
                }
                bankClips[bank] = new int[unique.Count]; unique.CopyTo(bankClips[bank]);
            }
            clips = states.ToArray();
        }
        internal int Count => references.Length;
        internal int References(int bank) => references[bank];
        internal void Acquire(int bank)
        {
            references[bank]++;
            foreach (int index in bankClips[bank])
            {
                var state = clips[index];
                if (state.References++ != 0 || state.Clip == null) continue;
                if (state.Clip.loadState == AudioDataLoadState.Unloaded)
                { state.OwnedLoad = true; state.Clip.LoadAudioData(); }
            }
        }
        internal void Release(int bank)
        {
            if (references[bank] == 0) return;
            references[bank]--;
            foreach (int index in bankClips[bank]) clips[index].References--;
            Tick();
        }
        internal bool Ready(int bank)
        {
            if (references[bank] == 0) return false;
            foreach (int index in bankClips[bank])
                if (clips[index].Clip == null || clips[index].Clip.loadState != AudioDataLoadState.Loaded) return false;
            return true;
        }
        internal bool Failed(int bank)
        {
            foreach (int index in bankClips[bank])
                if (clips[index].Clip == null || clips[index].Clip.loadState == AudioDataLoadState.Failed) return true;
            return false;
        }
        internal void Tick()
        {
            foreach (var state in clips)
            {
                if (state.References != 0 || !state.OwnedLoad || state.Clip == null) continue;
                if (state.Clip.loadState == AudioDataLoadState.Loading) continue;
                if (state.Clip.loadState == AudioDataLoadState.Loaded) state.Clip.UnloadAudioData();
                state.OwnedLoad = false;
            }
        }
        internal void Shutdown()
        {
            Array.Clear(references, 0, references.Length);
            foreach (var state in clips) state.References = 0;
            Tick();
        }
    }
}
