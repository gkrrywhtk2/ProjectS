using UnityEngine;

public class HeroManager : MonoBehaviour
{
    [SerializeField] private HeroData[] heroDataSO;
    [SerializeField] private int selectedHeroIndex;
    [SerializeField] private BaseHeroStatus baseHeroStatus;
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private bool applyOnAwake = true;

    public HeroData[] HeroDataSO => heroDataSO;
    public int SelectedHeroIndex => selectedHeroIndex;

    private void Awake()
    {
        if (!applyOnAwake)
        {
            return;
        }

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
        selectedHeroIndex = heroIndex;

        if (applyNow)
        {
            ApplySelectedHeroData();
        }
    }

    public void ApplySelectedHeroData()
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

        baseHeroStatus.ApplyHeroData(selectedHeroData);
        ApplyHeroVisual(selectedHeroData);
    }

    private void ApplyHeroVisual(HeroData heroData)
    {
        if (heroData == null || targetAnimator == null || heroData.AnimatorController == null)
        {
            return;
        }

        targetAnimator.runtimeAnimatorController = heroData.AnimatorController;
    }
}
