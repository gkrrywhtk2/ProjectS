public static class MonsterStatValueTable
{
    public static float GetMoveSpeed(MonsterData.MoveSpeedGrade grade)
    {
        switch (grade)
        {
            case MonsterData.MoveSpeedGrade.Low:
                return 0.2f;

            case MonsterData.MoveSpeedGrade.High:
                return 0.4f;

            default:
                return 0.3f;
        }
    }

    public static float GetAttackPower(MonsterData.AttackPowerGrade grade)
    {
        switch (grade)
        {
            case MonsterData.AttackPowerGrade.Low:
                return 5f;

            case MonsterData.AttackPowerGrade.High:
                return 20f;

            default:
                return 10f;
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
