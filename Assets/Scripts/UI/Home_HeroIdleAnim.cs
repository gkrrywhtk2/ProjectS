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

    private void OnEnable()
    {
        CacheReferences();
        RefreshSelectedHero(heroManager != null ? heroManager.SelectedHeroIndex : 0);
    }

    private void OnDisable()
    {
        SetSkeletonAnimationsActive(false, -1);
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

        bool pageIsVisible = isActiveAndEnabled && gameObject.activeInHierarchy;
        SetSkeletonAnimationsActive(pageIsVisible, selectedHeroIndex);
    }

    private void SetSkeletonAnimationsActive(bool isActive, int selectedHeroIndex)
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

            bool shouldBeActive = isActive && i == selectedHeroIndex;
            if (shouldBeActive)
            {
                skeletonAnimation.gameObject.SetActive(true);
                skeletonAnimation.enabled = true;
            }
            else
            {
                skeletonAnimation.enabled = false;
                skeletonAnimation.gameObject.SetActive(false);
            }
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
