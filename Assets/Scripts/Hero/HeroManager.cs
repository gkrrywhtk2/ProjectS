using UnityEngine;

public class HeroManager : MonoBehaviour
{
    [SerializeField] private HeroData[] heroDataSO;
    [SerializeField] private int selectedHeroIndex;
    [SerializeField] private BaseHeroStatus baseHeroStatus;
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private Home_HeroIdleAnim homeHeroIdleAnim;
    [SerializeField] private bool applyOnAwake = true;

    public HeroData[] HeroDataSO => heroDataSO;
    public int SelectedHeroIndex => selectedHeroIndex;

    private void Awake()
    {
        if (!applyOnAwake)
        {
            return;
        }

        ApplySavedSelectedHeroIndex();
        ApplySelectedHeroData();
    }

    private void Reset()
    {
        if (baseHeroStatus == null)
        {
            baseHeroStatus = GetComponent<BaseHeroStatus>();
        }

        if (targetAnimator == null)
        {
            targetAnimator = GetComponentInChildren<Animator>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (heroProgressManager == null)
        {
            heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        }

        if (homeHeroIdleAnim == null)
        {
            homeHeroIdleAnim = FindFirstObjectByType<Home_HeroIdleAnim>(FindObjectsInactive.Include);
        }
    }

    private void OnValidate()
    {
        if (baseHeroStatus == null)
        {
            baseHeroStatus = GetComponent<BaseHeroStatus>();
        }

        if (heroDataSO != null && heroDataSO.Length > 0)
        {
            selectedHeroIndex = Mathf.Clamp(selectedHeroIndex, 0, heroDataSO.Length - 1);
        }

        if (targetAnimator == null)
        {
            targetAnimator = GetComponentInChildren<Animator>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (heroProgressManager == null)
        {
            heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        }

        if (homeHeroIdleAnim == null)
        {
            homeHeroIdleAnim = FindFirstObjectByType<Home_HeroIdleAnim>(FindObjectsInactive.Include);
        }

        if (!Application.isPlaying)
        {
            ApplySelectedHeroData();
        }
    }

    public HeroData GetSelectedHeroData()
    {
        if (heroDataSO == null || heroDataSO.Length == 0)
        {
            return null;
        }

        if (selectedHeroIndex < 0 || selectedHeroIndex >= heroDataSO.Length)
        {
            return null;
        }

        return heroDataSO[selectedHeroIndex];
    }

    public void SetSelectedHeroIndex(int heroIndex, bool applyNow = true)
    {
        if (heroDataSO != null && heroDataSO.Length > 0)
        {
            heroIndex = Mathf.Clamp(heroIndex, 0, heroDataSO.Length - 1);
        }

        selectedHeroIndex = heroIndex;
        LoadingHeroMemory.Remember(GetSelectedHeroData());

        if (applyNow)
        {
            ApplySelectedHeroData();
        }
    }

    public bool TrySetSelectedHeroId(string heroId, bool applyNow = true)
    {
        if (heroDataSO == null || string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        for (int i = 0; i < heroDataSO.Length; i++)
        {
            HeroData heroData = heroDataSO[i];
            if (heroData == null || !string.Equals(heroData.HeroId, heroId, System.StringComparison.Ordinal))
            {
                continue;
            }

            SetSelectedHeroIndex(i, applyNow);
            return true;
        }

        return false;
    }

    public void ApplySelectedHeroData()
    {
        ApplySelectedHeroData(null);
    }

    public void RestoreAccountHero()
    {
        ApplySavedSelectedHeroIndex();
        ApplySelectedHeroData();
    }

    public void ApplySelectedHeroData(HeroProgressData selectedHeroProgress)
    {
        if (baseHeroStatus == null)
        {
            baseHeroStatus = GetComponent<BaseHeroStatus>();
        }

        if (targetAnimator == null)
        {
            targetAnimator = GetComponentInChildren<Animator>();
        }

        HeroData selectedHeroData = GetSelectedHeroData();
        if (baseHeroStatus == null || selectedHeroData == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            HeroProgressData progressData = selectedHeroProgress ?? GetSelectedHeroProgress(selectedHeroData);
            int attackPower = HeroGrowthStatCalculator.GetAttackPower(selectedHeroData, progressData);
            baseHeroStatus.SetBaseStats(
                attackPower,
                selectedHeroData.AttackSpeed,
                selectedHeroData.CriticalChance,
                selectedHeroData.CriticalDamage);
        }
        else
        {
            baseHeroStatus.ApplyHeroData(selectedHeroData);
        }

        ApplyStartingSkills(selectedHeroData);
        ApplyHeroVisual(selectedHeroData);
        ApplyHomeHeroIdleAnimation();
    }

    private void ApplyStartingSkills(HeroData heroData)
    {
        if (heroData == null)
        {
            return;
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        skillManager?.ApplyStartingSkills(heroData.StartingSkills);
    }

    private void ApplyHeroVisual(HeroData heroData)
    {
        if (heroData == null || targetAnimator == null || heroData.AnimatorController == null)
        {
            return;
        }

        targetAnimator.runtimeAnimatorController = heroData.AnimatorController;
    }

    private void ApplyHomeHeroIdleAnimation()
    {
        if (homeHeroIdleAnim == null)
        {
            homeHeroIdleAnim = FindFirstObjectByType<Home_HeroIdleAnim>(FindObjectsInactive.Include);
        }

        homeHeroIdleAnim?.RefreshSelectedHero(selectedHeroIndex);
    }

    private void ApplySavedSelectedHeroIndex()
    {
        if (heroDataSO == null || heroDataSO.Length == 0)
        {
            return;
        }

        EnsureHeroProgressManager();
        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroDataSO);
        TrySetSelectedHeroId(userHeroCollectionData?.selectedHeroId, false);
    }

    private HeroProgressData GetSelectedHeroProgress(HeroData selectedHeroData)
    {
        if (selectedHeroData == null || heroDataSO == null)
        {
            return null;
        }

        EnsureHeroProgressManager();
        return heroProgressManager.GetProgress(heroDataSO, selectedHeroData.HeroId);
    }

    private void EnsureHeroProgressManager()
    {
        if (heroProgressManager != null)
        {
            return;
        }

        heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        if (heroProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(HeroProgressManager));
            heroProgressManager = managerObject.AddComponent<HeroProgressManager>();
        }
    }

    void OnApplicationPause(bool paused) { if (paused) LoadingHeroMemory.Flush(); }
    void OnApplicationQuit() => LoadingHeroMemory.Flush();
}
