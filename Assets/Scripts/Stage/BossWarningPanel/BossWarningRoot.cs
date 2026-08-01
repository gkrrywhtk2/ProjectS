using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BossWarningRoot : MonoBehaviour
{
    [SerializeField, Min(0f)] private float displaySeconds = 3f;
    [SerializeField, Min(0.01f)] private float decoBlinkIntervalSeconds = 1f;
    [SerializeField] private string eliteText = "Elite";
    [SerializeField] private string bossText = "Boss";
    [SerializeField] private bool hideOnAwake = true;
    public Animator animator;

    public WarningElement[] elements;

    private Coroutine showRoutine;
    private CanvasGroup canvasGroup;

    private void Awake()
    {
        CacheCanvasGroup();
        if (hideOnAwake)
        {
            SetVisible(false);
        }
    }

    public void Show(StageSpawnEventType eventType)
    {
        Show(GetWarningText(eventType));
    }

    public void Show(string warningText)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        if (showRoutine != null)
        {
            StopCoroutine(showRoutine);
        }

        ApplyText(warningText);
        SetDecoVisible(true);
        SetVisible(true);
        ResetAnimator();

        if (!isActiveAndEnabled)
        {
            Debug.LogWarning("[BossWarningRoot] Warning root is not active in hierarchy. Keep its parent UI objects active and hide with CanvasGroup instead.", this);
            return;
        }

        showRoutine = StartCoroutine(ShowRoutine());
    }

    public void Hide()
    {
        if (showRoutine != null)
        {
            StopCoroutine(showRoutine);
            showRoutine = null;
        }

        SetDecoVisible(true);
        SetVisible(false);
    }

    private IEnumerator ShowRoutine()
    {
        float elapsedSeconds = 0f;
        float nextBlinkSeconds = Mathf.Max(0.01f, decoBlinkIntervalSeconds);
        bool decoVisible = true;

        while (elapsedSeconds < displaySeconds)
        {
            yield return null;
            elapsedSeconds += Time.unscaledDeltaTime;

            if (elapsedSeconds < nextBlinkSeconds)
            {
                continue;
            }

            decoVisible = !decoVisible;
            SetDecoVisible(decoVisible);
            nextBlinkSeconds += Mathf.Max(0.01f, decoBlinkIntervalSeconds);
        }

        Hide();
    }

    private string GetWarningText(StageSpawnEventType eventType)
    {
        return eventType == StageSpawnEventType.BossMonster ? bossText : eliteText;
    }

    private void ResetAnimator()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }

        if (animator == null)
        {
            return;
        }

        animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        animator.speed = 1f;
        animator.Rebind();
        animator.Update(0f);
    }

    private void CacheCanvasGroup()
    {
        if (canvasGroup != null)
        {
            return;
        }

        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
    }

    private void SetVisible(bool visible)
    {
        CacheCanvasGroup();
        canvasGroup.alpha = visible ? 1f : 0f;
        canvasGroup.interactable = visible;
        canvasGroup.blocksRaycasts = visible;
    }

    private void ApplyText(string warningText)
    {
        if (elements == null)
        {
            return;
        }

        for (int index = 0; index < elements.Length; index++)
        {
            TMP_Text text = elements[index] != null ? elements[index].text : null;
            if (text != null)
            {
                text.text = warningText;
            }
        }
    }

    private void SetDecoVisible(bool visible)
    {
        if (elements == null)
        {
            return;
        }

        for (int index = 0; index < elements.Length; index++)
        {
            Image deco = elements[index] != null ? elements[index].deco : null;
            if (deco != null)
            {
                deco.enabled = visible;
            }
        }
    }

    private void OnDisable()
    {
        if (showRoutine != null)
        {
            StopCoroutine(showRoutine);
            showRoutine = null;
        }
    }
}
