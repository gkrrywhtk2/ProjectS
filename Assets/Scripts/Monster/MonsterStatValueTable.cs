public static class MonsterStatValueTable
{
    public static float GetMoveSpeed(MonsterData.MoveSpeedGrade grade)
    {
        switch (grade)
        {
            case MonsterData.MoveSpeedGrade.Low:
                return 0.15f;

            case MonsterData.MoveSpeedGrade.High:
                return 0.4f;

            default:
                return 0.25f;
        }
    }

    public static float GetAttackPower(MonsterData.AttackPowerGrade grade)
    {
        switch (grade)
        {
            case MonsterData.AttackPowerGrade.Low:
                return 50f;

            case MonsterData.AttackPowerGrade.High:
                return 75f;

            default:
                return 100f;
        }
    }

    public static float GetAttackSpeed(MonsterData.AttackSpeedGrade grade)
    {
        switch (grade)
        {
            case MonsterData.AttackSpeedGrade.Low:
                return 0.5f;

            case MonsterData.AttackSpeedGrade.High:
                return 1f;

            default:
                return 0.75f;
        }
    }
}
