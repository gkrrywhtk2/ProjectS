public static class MonsterStatValueTable
{
    public static float GetMoveSpeed(MonsterData.MoveSpeedGrade grade)
    {
        switch (grade)
        {
            case MonsterData.MoveSpeedGrade.VeryLow:
                return 0.09f;

            case MonsterData.MoveSpeedGrade.Low:
                return 0.12f;

            case MonsterData.MoveSpeedGrade.High:
                return 0.18f;

            case MonsterData.MoveSpeedGrade.VeryHigh:
                return 0.21f;

            default:
                return 0.15f;
        }
    }

    public static float GetAttackPower(MonsterData.AttackPowerGrade grade)
    {
        switch (grade)
        {
            case MonsterData.AttackPowerGrade.Low:
                return 10f;

            case MonsterData.AttackPowerGrade.High:
                return 40f;

            default:
                return 20f;
        }
    }

    public static float GetAttackSpeed(MonsterData.AttackSpeedGrade grade)
    {
        switch (grade)
        {
            case MonsterData.AttackSpeedGrade.Low:
                return 5f;

            case MonsterData.AttackSpeedGrade.High:
                return 2f;

            default:
                return 4f;
        }
    }
}
