public sealed class TutorialHintPolicy
{
    float idleSeconds, noProgressSeconds;
    int cycles;
    bool requested;
    public string LastReason { get; private set; }
    public void Reset() { idleSeconds = noProgressSeconds = 0; cycles = 0; requested = false; }
    public void Input() { idleSeconds = 0; }
    public void Progress() { noProgressSeconds = 0; }
    public void RequestHelp() { requested = true; }
    public bool Tick(float seconds, bool learned, bool readingOrPaused)
    {
        if (readingOrPaused || learned) return false;
        idleSeconds += seconds; noProgressSeconds += seconds;
        if (!requested && (cycles >= 2 || idleSeconds < 4f && noProgressSeconds < 8f)) return false;
        LastReason = requested ? "requested" : idleSeconds >= 4f ? "idle" : "no_progress";
        requested = false; cycles++; idleSeconds = noProgressSeconds = 0;
        return true;
    }
}
