using System;
using System.Collections.Generic;

public static class TutorialChoicePolicy
{
    public static string Id(TraitUpgradeCandidate candidate) => candidate.IsSkillAcquire
        ? "acquire:" + candidate.SkillId
        : $"trait:{candidate.SkillId}:{candidate.TraitId}:{candidate.NextLevel}";

    public static void Build(int choiceIndex, SkillTraitUpgradeManager traits, List<TraitUpgradeCandidate> destination)
    {
        BuildPool(choiceIndex, traits, destination);
        if (destination.Count < 3)
            throw new InvalidOperationException("Tutorial requires three available choices.");
        // Sample without replacement from every legal node, regardless of rarity.
        for (int i = 0; i < 3; i++)
        {
            int swap = UnityEngine.Random.Range(i, destination.Count);
            (destination[i], destination[swap]) = (destination[swap], destination[i]);
        }
        destination.RemoveRange(3, destination.Count - 3);
    }

    public static void BuildPool(int choiceIndex, SkillTraitUpgradeManager traits, List<TraitUpgradeCandidate> destination)
    {
        if (choiceIndex < 0 || choiceIndex > 2)
            throw new InvalidOperationException("Unexpected tutorial choice.");
        destination.Clear();
        foreach (var candidate in traits.BuildAvailableUpgradeCandidates())
        {
            bool eligible = choiceIndex == 1
                ? Array.IndexOf(TutorialCatalog.AcquireChoices, Id(candidate)) >= 0
                : candidate.IsTraitUpgrade && candidate.SkillId == 0;
            if (eligible && traits.TryGetCandidatePresentation(candidate, out _)) destination.Add(candidate);
        }
    }

    public static void Restore(string[] choices, SkillTraitUpgradeManager traits)
    {
        var candidates = new List<TraitUpgradeCandidate>(3);
        for (int i = 0; i < choices.Length; i++)
        {
            BuildPool(i, traits, candidates);
            bool applied = false;
            foreach (var candidate in candidates)
                if (Id(candidate) == choices[i])
                {
                    applied = traits.TryApplyUpgrade(candidate);
                    if (applied && candidate.IsTraitUpgrade) SkillDamageRuntimeCache.RecordSkillChoice(candidate.SkillId);
                    break;
                }
            if (!applied) throw new InvalidOperationException("Cannot restore training choice: " + choices[i]);
        }
    }
}
