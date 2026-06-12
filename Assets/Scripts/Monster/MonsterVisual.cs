using UnityEngine;

public class MonsterVisual : MonoBehaviour
{
    [SerializeField] private Animator targetAnimator;
    public GameObject flame;

    private void Awake()
    {
        CacheAnimator();
    }

    public void SetAnimatorController(RuntimeAnimatorController controller)
    {
        Animator animator = CacheAnimator();
        if (animator == null)
        {
            Debug.LogWarning($"[MonsterVisual] Animator is missing on {name}.");
            return;
        }

        if (controller == null)
        {
            Debug.LogWarning($"[MonsterVisual] Animator controller is missing on {name}.");
            return;
        }

        animator.runtimeAnimatorController = controller;
    }

    private Animator CacheAnimator()
    {
        if (targetAnimator == null)
        {
            targetAnimator = GetComponentInChildren<Animator>();
        }

        return targetAnimator;
    }
}
