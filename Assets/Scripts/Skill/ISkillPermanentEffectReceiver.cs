public interface ISkillPermanentEffectReceiver
{
    void ResetPermanentEffects();
    void AddPermanentFinalDamageBonusPercent(float percent);
    void AddPermanentPenetrationBonus(int amount);
    void AddPermanentCooldownReductionPercent(float percent);
    void AddPermanentCriticalDamageBonusPercent(float percent);
}
