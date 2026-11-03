using System;
using UnityEngine;

public static class TutorialAttackEvents
{
    public static event Action<int, int> Produced;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Produced = null; }
    public static void Report(int skillId)
    { if (CombatSessionContext.IsTutorial) Produced?.Invoke(CombatSessionContext.Generation, skillId); }
}
