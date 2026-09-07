using Spine.Unity;
using UnityEngine;

public class Home_HeroIdleAnim : MonoBehaviour
{
    public SkeletonAnimation[] skeletonAnimations;
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroHomeController heroHomeController;
    public GameObject skeletionRoot;
    private void Awake()
    {
        CacheReferences();
    }

    private void OnValidate()
    {
        CacheReferences();
    }

    public void RefreshSelectedHero(int selectedHeroIndex)
    {
        if (skeletonAnimations == null)
        {
            return;
        }

        for (int i = 0; i < skeletonAnimations.Length; i++)
        {
            SkeletonAnimation skeletonAnimation = skeletonAnimations[i];
            if (skeletonAnimation == null)
            {
                continue;
            }

            skeletonAnimation.gameObject.SetActive(i == selectedHeroIndex);
        }
    }

    public void OpenSelectedHeroDetail()
    {
        CacheReferences();

        if (heroManager == null || heroHomeController == null)
        {
            Debug.LogWarning("[Home_HeroIdleAnim] Missing reference for opening selected hero detail.", this);
            return;
        }

        HeroData selectedHeroData = heroManager.GetSelectedHeroData();
        if (selectedHeroData == null || string.IsNullOrWhiteSpace(selectedHeroData.HeroId))
        {
            return;
        }

        heroHomeController.OpenHeroDetailFromHomeBasic(selectedHeroData.HeroId, gameObject);
        gameObject.SetActive(false);
    }

    private void CacheReferences()
    {
        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
        }

        if (heroHomeController == null)
        {
            heroHomeController = FindFirstObjectByType<HeroHomeController>(FindObjectsInactive.Include);
        }
    }
}
