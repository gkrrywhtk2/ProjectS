using System;
using UnityEngine;

[CreateAssetMenu(menuName = "ProjectS/Tutorial/Sequence")]
public sealed class TutorialSequence : ScriptableObject
{
    [Serializable] public sealed class Spawn
    {
        public MonsterData monster;
        public float atSeconds;
        public Vector2 viewport;
        public float health = 20, speed = .25f, attack = 2;
        public int experience, targetSide;
        public bool waitForPreviousDefeated;
        public bool explainBoxDefense;
        public bool explainBossBeforeSpawn;
    }
    [Serializable] public sealed class Wave
    {
        public string stepId;
        public Spawn[] spawns;
    }
    public string tutorialId = TutorialCatalog.Id;
    public int contentVersion = TutorialCatalog.Version;
    public Sprite background;
    public Vector3 backgroundScale = new Vector3(1.4f, 1.4f, 1);
    public string trainingHeroId = "hero_shuri";
    public float attackPower = 10, attackSpeed = 100, boxHealth = 100;
    public MonsterData practiceMonster;
    public Wave[] waves;

    public void Validate()
    {
        if (tutorialId != TutorialCatalog.Id || contentVersion != TutorialCatalog.Version
            || background == null || practiceMonster == null || waves == null || waves.Length != 5
            || attackPower <= 0 || attackSpeed <= 0 || boxHealth <= 0)
            throw new InvalidOperationException("Tutorial sequence is incomplete.");
        for (int i = 0; i < waves.Length; i++)
        {
            var wave = waves[i];
            if (wave?.spawns == null || wave.spawns.Length != TutorialCatalog.WaveEnemyCounts[i]
                || string.IsNullOrWhiteSpace(wave.stepId)) throw new InvalidOperationException("Tutorial wave is incomplete.");
            int exp = 0;
            float previous = -1;
            foreach (var spawn in wave.spawns)
            {
                if (spawn == null || spawn.monster == null || spawn.health <= 0 || spawn.speed < 0
                    || spawn.attack < 0 || spawn.experience < 0 || spawn.atSeconds < previous)
                    throw new InvalidOperationException("Tutorial spawn is invalid.");
                exp += spawn.experience; previous = spawn.atSeconds;
            }
            if (exp != TutorialCatalog.WaveExperience[i]) throw new InvalidOperationException("Tutorial wave EXP differs from the server catalog.");
        }
    }
}
