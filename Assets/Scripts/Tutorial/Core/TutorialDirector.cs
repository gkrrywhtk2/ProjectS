using System;
using System.Collections.Generic;

// Only real gameplay signals can satisfy a lesson. Animation and elapsed time cannot.
public sealed class TutorialDirector
{
    readonly HashSet<int> living = new HashSet<int>();
    readonly HashSet<int> resolved = new HashSet<int>();
    int manualAimRevision;
    bool leftHit, rightHit, upgradedHit, acquiredAttack;
    int selectedSkill = -1;
    bool choiceApplied;
    public int Wave { get; private set; }
    public int Generation { get; private set; }
    public bool SpawningComplete { get; private set; }
    public int LivingCount => living.Count;
    public bool Learned => Wave switch
    {
        1 => manualAimRevision > 0 && leftHit && rightHit,
        2 => choiceApplied && upgradedHit,
        3 => choiceApplied && acquiredAttack,
        4 => choiceApplied,
        5 => true,
        _ => false
    };

    public void BeginWave(int wave)
    {
        if (wave < 1 || wave > TutorialCatalog.WaveCount) throw new ArgumentOutOfRangeException(nameof(wave));
        Wave = wave; Generation++;
        living.Clear(); resolved.Clear();
        manualAimRevision = 0; selectedSkill = -1;
        leftHit = rightHit = upgradedHit = acquiredAttack = choiceApplied = SpawningComplete = false;
    }

    public void Spawned(int generation, int spawnId)
    { if (generation == Generation && !resolved.Contains(spawnId)) living.Add(spawnId); }
    public void FinishSpawning(int generation)
    { if (generation == Generation) SpawningComplete = true; }
    public void ManualAimChanged() { manualAimRevision++; }
    public void ChoiceApplied(int skillId, bool acquired)
    {
        choiceApplied = true;
        if (acquired) selectedSkill = skillId;
    }
    public void DamageResolved(int generation, int spawnId, int skillId, float damage, int targetSide)
    {
        if (generation != Generation || damage <= 0 || !living.Contains(spawnId)) return;
        if (manualAimRevision > 0 && skillId == 0)
        { if (targetSide < 0) leftHit = true; if (targetSide > 0) rightHit = true; }
        if (choiceApplied && skillId == 0) upgradedHit = true;
        if (selectedSkill >= 0 && skillId == selectedSkill) acquiredAttack = true;
    }
    public void AttackProduced(int skillId)
    { if (choiceApplied && selectedSkill >= 0 && skillId == selectedSkill) acquiredAttack = true; }
    public bool DeathResolved(int generation, int spawnId)
    {
        if (generation != Generation || !living.Remove(spawnId)) return false;
        return resolved.Add(spawnId);
    }
    public bool CanComplete(bool hasPendingExperience, bool choiceOpen, bool boxAlive) =>
        SpawningComplete && living.Count == 0 && Learned && !hasPendingExperience && !choiceOpen && boxAlive;
}
