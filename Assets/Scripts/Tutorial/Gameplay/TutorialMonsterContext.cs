public interface ITutorialMonsterEvents
{
    void OnTrainingDamage(TutorialMonsterContext context, int skillId, float amount);
    void OnTrainingDeath(TutorialMonsterContext context);
}

// The existing MonsterSpawnContext is a trait callback. This payload travels in
// its RuntimeStats and is installed before activation; no MonsterData is edited.
public sealed class TutorialMonsterContext
{
    public readonly int RunGeneration, WaveGeneration, SpawnId, TargetSide, Experience;
    public readonly float Speed, Attack;
    public readonly ITutorialMonsterEvents Sink;
    public TutorialMonsterContext(int run, int wave, int spawn, int side, int experience,
        float speed, float attack, ITutorialMonsterEvents sink)
    {
        RunGeneration = run; WaveGeneration = wave; SpawnId = spawn; TargetSide = side;
        Experience = experience; Speed = speed; Attack = attack; Sink = sink;
    }
}
