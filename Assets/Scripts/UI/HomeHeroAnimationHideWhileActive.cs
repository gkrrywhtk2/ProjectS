using UnityEngine;

[DisallowMultipleComponent]
public sealed class HomeHeroAnimationHideWhileActive : MonoBehaviour
{
    [SerializeField] private Home_HeroIdleAnim homeHeroIdleAnim;

    private void OnEnable()
    {
        if (homeHeroIdleAnim == null)
        {
            homeHeroIdleAnim = FindFirstObjectByType<Home_HeroIdleAnim>(FindObjectsInactive.Include);
        }

        if (homeHeroIdleAnim != null)
        {
            homeHeroIdleAnim.SetSkeletonAnimationsHidden(this, true);
        }
    }

    private void OnDisable()
    {
        if (homeHeroIdleAnim != null)
        {
            homeHeroIdleAnim.SetSkeletonAnimationsHidden(this, false);
        }
    }
}
