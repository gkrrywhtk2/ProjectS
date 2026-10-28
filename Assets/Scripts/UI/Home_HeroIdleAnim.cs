using System.Collections.Generic;
using Spine.Unity;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(10000)]
public class Home_HeroIdleAnim : MonoBehaviour
{
    public SkeletonAnimation[] skeletonAnimations;
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroHomeController heroHomeController;
    public GameObject skeletionRoot;
    private readonly HashSet<UnityEngine.Object> skeletonAnimationHideRequests = new();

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

    private void LateUpdate()
    {
        // These are world-space renderers, so a UI panel cannot reliably cover
        // them. Recheck the actual home page visibility after UI state changes.
        RefreshSelectedHero(heroManager != null ? heroManager.SelectedHeroIndex : 0);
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

        skeletonAnimationHideRequests.RemoveWhere(requester => requester == null);
        bool pageIsVisible = isActiveAndEnabled && gameObject.activeInHierarchy
            && skeletonAnimationHideRequests.Count == 0
            && !HasActiveFullScreenOverlay();
        SetSkeletonAnimationsActive(pageIsVisible, selectedHeroIndex);
    }

    private bool HasActiveFullScreenOverlay()
    {
        if (transform is not RectTransform homeRect || transform.parent == null)
        {
            return false;
        }

        float minimumWidth = homeRect.rect.width * 0.8f;
        float minimumHeight = homeRect.rect.height * 0.8f;
        Transform canvasRoot = transform.parent;
        for (int index = transform.GetSiblingIndex() + 1; index < canvasRoot.childCount; index++)
        {
            Transform sibling = canvasRoot.GetChild(index);
            if (sibling is not RectTransform overlayRect || !sibling.gameObject.activeInHierarchy)
            {
                continue;
            }

            // Toasts use a full-screen layout root but only display a brief
            // notification strip. Keep the home hero visible behind them.
            if (sibling.TryGetComponent<ToastMessage>(out _))
            {
                continue;
            }

            // Tabs and the top bar are visible with Home_Basic. Full-screen
            // pages and popups above it own the central view instead.
            if (overlayRect.rect.width < minimumWidth
                || overlayRect.rect.height < minimumHeight)
            {
                continue;
            }

            if (HasVisibleGraphic(sibling))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasVisibleGraphic(Transform root)
    {
        if (root.TryGetComponent(out Graphic graphic)
            && graphic.isActiveAndEnabled
            && graphic.color.a > 0.001f)
        {
            return true;
        }

        for (int index = 0; index < root.childCount; index++)
        {
            Transform child = root.GetChild(index);
            if (child.gameObject.activeInHierarchy && HasVisibleGraphic(child))
            {
                return true;
            }
        }

        return false;
    }

    public void SetSkeletonAnimationsHidden(UnityEngine.Object requester, bool hidden)
    {
        if (requester == null)
        {
            return;
        }

        // Each active overlay owns a request, so closing one overlay cannot
        // reveal the hero while another overlay still covers the home screen.
        bool changed = hidden
            ? skeletonAnimationHideRequests.Add(requester)
            : skeletonAnimationHideRequests.Remove(requester);
        if (changed)
        {
            CacheReferences();
            RefreshSelectedHero(heroManager != null ? heroManager.SelectedHeroIndex : 0);
        }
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
                if (!skeletonAnimation.gameObject.activeSelf)
                {
                    skeletonAnimation.gameObject.SetActive(true);
                }

                if (!skeletonAnimation.enabled)
                {
                    skeletonAnimation.enabled = true;
                }
            }
            else
            {
                if (skeletonAnimation.enabled)
                {
                    skeletonAnimation.enabled = false;
                }

                if (skeletonAnimation.gameObject.activeSelf)
                {
                    skeletonAnimation.gameObject.SetActive(false);
                }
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
