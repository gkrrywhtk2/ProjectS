using System;

public static class TutorialCatalog
{
    public const string Id = "first-battle";
    public const int Version = 1;
    public const int WaveCount = 5;
    public const string FirstChoice = "trait:0:0:1";
    public static readonly int[] WaveExperience = { 15, 20, 60, 80, 55 };
    public static readonly int[] WaveEnemyCounts = { 3, 4, 6, 8, 11 };
    public static readonly int[] CheckpointLevels = { 1, 1, 2, 3, 4, 4 };
    public static readonly int[] CheckpointExperience = { 0, 15, 5, 5, 5, 60 };
    public static readonly string[] AcquireChoices = { "acquire:3", "acquire:5", "acquire:6" };
    public static readonly string[] FinalChoices = { "trait:0:0:2", "trait:0:1:1", "trait:0:2:1" };

    // These are independent nodes, not sequential ranks. Only piercing follow-ups
    // (4:2 / 4:3) require the piercing unlock (4:1); acquired nodes cannot repeat.
    public static bool IsShurikenChoice(string choice, string previous = null)
    {
        if (choice == previous) return false;
        for (int trait = 0; trait <= 4; trait++)
            for (int level = 1; level <= (trait == 1 ? 2 : 3); level++)
                if (choice == $"trait:0:{trait}:{level}")
                    return trait != 4 || level == 1 || previous == "trait:0:4:1";
        return false;
    }

    public static void Validate(TutorialCheckpoint checkpoint)
    {
        if (checkpoint == null || checkpoint.completedWave < 0 || checkpoint.completedWave > WaveCount)
            throw new InvalidOperationException("Invalid tutorial checkpoint.");
        int wave = checkpoint.completedWave;
        int count = Math.Max(0, Math.Min(3, wave - 1));
        if (checkpoint.choices == null || checkpoint.choices.Length != count
            || checkpoint.level != CheckpointLevels[wave] || checkpoint.exp != CheckpointExperience[wave]
            || count > 0 && !IsShurikenChoice(checkpoint.choices[0])
            || count > 1 && Array.IndexOf(AcquireChoices, checkpoint.choices[1]) < 0
            || count > 2 && !IsShurikenChoice(checkpoint.choices[2], checkpoint.choices[0]))
            throw new InvalidOperationException("Tutorial checkpoint does not match content version 1.");
    }
}
