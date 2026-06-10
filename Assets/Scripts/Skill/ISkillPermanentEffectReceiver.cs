public interface ISkillPermanentEffectReceiver
{
    void ResetPermanentEffects();
    void AddPermanentFinalDamageBonusPercent(float percent);
    void AddPermanentPenetrationBonus(int amount);
}
