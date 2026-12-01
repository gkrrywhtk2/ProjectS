using NUnit.Framework;
using UnityEditor;

public class StageRecommendedCombatPowerTests
{
    private const string ProfileFolder = "Assets/Scripts/Stage/StageProfile";

    [Test]
    public void NormalStageProfiles_HaveIncreasingPositiveRecommendedCombatPower()
    {
        int previous = 0;
        int count = 0;
        for (int stage = 1; stage <= 5; stage++)
        {
            for (int level = 1; level <= 9; level++)
            {
                string path = $"{ProfileFolder}/Stage{stage}/StageSpawnProfile_Stage{stage}_Lv{level}.asset";
                StageSpawnProfile profile = AssetDatabase.LoadAssetAtPath<StageSpawnProfile>(path);
                Assert.IsNotNull(profile, path);
                Assert.Greater(profile.RecommendedCombatPower, 0, path);
                Assert.GreaterOrEqual(profile.RecommendedCombatPower, previous, path);
                previous = profile.RecommendedCombatPower;
                count++;
            }
        }

        Assert.AreEqual(45, count);
    }
}
