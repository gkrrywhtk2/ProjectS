namespace ProjectS.Audio
{
    /// <summary>Bounded, allocation-free coalescing by semantic family. Nothing survives the frame flush.</summary>
    public sealed class CombatAudioAccumulator
    {
        const int Capacity = AudioLimits.IdCapacity + AudioLimits.FamilyCapacity;
        readonly SoundId[] ids = new SoundId[Capacity];
        readonly float[] strongest = new float[Capacity];
        readonly bool[] pending = new bool[Capacity];
        readonly int[] active = new int[Capacity];
        int count;
        internal bool Report(SoundId id, SoundFamily family, float intensity)
        {
            int key = family == SoundFamily.None ? (int)id : AudioLimits.IdCapacity + (int)family;
            bool coalesced = pending[key];
            if (!pending[key]) { pending[key] = true; active[count++] = key; ids[key] = id; strongest[key] = intensity; }
            else if (intensity > strongest[key]) { ids[key] = id; strongest[key] = intensity; }
            return coalesced;
        }
        internal void Flush(GameAudioService service)
        {
            for (int i = 0; i < count; i++)
            {
                int key = active[i]; pending[key] = false;
                service.PlayAccumulated(ids[key], strongest[key]);
            }
            count = 0;
        }
        public void Clear()
        {
            for (int i = 0; i < count; i++) pending[active[i]] = false;
            count = 0;
        }
    }
}
