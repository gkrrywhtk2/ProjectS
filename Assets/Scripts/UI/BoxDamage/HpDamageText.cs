using TMPro;
using UnityEngine;

public class HpDamageText : MonoBehaviour
{
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private Animator animator;
    [SerializeField, Min(0.01f)] private float lifetime = 0.7f;
    [SerializeField] private float moveDownDistance = 70f;
    [SerializeField, Range(0f, 89f)] private float randomMoveAngle = 30f;

    RectTransform rectTransform;
    Vector2 startAnchoredPosition;
    Vector2 moveDirection = Vector2.down;
    float elapsedTime;
    bool isPlaying;
    readonly char[] numberBuffer = new char[DamageNumberFormatter.BufferSize];

    private void Awake()
    {
        CacheComponents();
    }

    private void OnEnable()
    {
        elapsedTime = 0f;
    }

    private void OnDisable()
    {
        isPlaying = false;
    }

    private void Update()
    {
        if (!isPlaying || rectTransform == null)
        {
            return;
        }

        elapsedTime += Time.deltaTime;
        float progress = Mathf.Clamp01(elapsedTime / lifetime);
        rectTransform.anchoredPosition = startAnchoredPosition + moveDirection * (moveDownDistance * progress);

        if (progress >= 1f)
        {
            isPlaying = false;
            gameObject.SetActive(false);
        }
    }

    public void Play(float damage, Vector2 anchoredPosition)
    {
        CacheComponents();
        startAnchoredPosition = anchoredPosition;
        moveDirection = GetRandomDownDirection();
        elapsedTime = 0f;
        isPlaying = true;

        if (rectTransform != null)
        {
            rectTransform.anchoredPosition = startAnchoredPosition;
        }

        if (valueText != null)
        {
            DamageNumberFormatter.SetValue(valueText, Mathf.CeilToInt(damage), numberBuffer, lossPrefix: true);
        }

        RestartAnimator();
    }

    Vector2 GetRandomDownDirection()
    {
        float angle = Random.Range(-randomMoveAngle, randomMoveAngle);
        return Quaternion.Euler(0f, 0f, angle) * Vector2.down;
    }

    void CacheComponents()
    {
        if (rectTransform == null)
        {
            rectTransform = GetComponent<RectTransform>();
        }

        if (valueText == null)
        {
            valueText = GetComponentInChildren<TMP_Text>(true);
        }

        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }
    }

    void RestartAnimator()
    {
        if (animator == null)
        {
            return;
        }

        animator.Rebind();
        animator.Update(0f);
    }
}
