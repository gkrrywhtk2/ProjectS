using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BossWarningRoot : MonoBehaviour
{
    [SerializeField, Min(0f)] private float displaySeconds = 3f;
    [SerializeField, Min(0f)] private float decoBlinkIntervalSeconds = 1f;
    [SerializeField, Min(0f)] private float hideBgCollapseSeconds = 0.15f;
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
        bool alreadyVisible = showRoutine != null;
        Show(GetWarningText(eventType));
        if (!alreadyVisible && isActiveAndEnabled && showRoutine != null
            && (eventType == StageSpawnEventType.BossMonster || eventType == StageSpawnEventType.SpecialMonster))
            UiAudioFeedback.Present(ProjectS.Audio.SoundId.BossWarning, UiAudioFeedback.Begin());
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
        ApplyElementAlphas();
        RestoreBgHeights();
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
        bool shouldBlinkDeco = decoBlinkIntervalSeconds > 0f;
        float nextBlinkSeconds = decoBlinkIntervalSeconds;
        bool decoVisible = true;

        while (elapsedSeconds < displaySeconds)
        {
            yield return null;
            elapsedSeconds += Time.unscaledDeltaTime;

            if (!shouldBlinkDeco || elapsedSeconds < nextBlinkSeconds)
            {
                continue;
            }

            decoVisible = !decoVisible;
            SetDecoVisible(decoVisible);
            nextBlinkSeconds += decoBlinkIntervalSeconds;
        }

        yield return CollapseBgRoutine();
        Hide();
    }

    private IEnumerator CollapseBgRoutine()
    {
        float collapseSeconds = Mathf.Max(0f, hideBgCollapseSeconds);
        if (collapseSeconds <= 0f)
        {
            SetBgHeight(0f);
            yield break;
        }

        CacheBgOriginalHeights();
        float elapsedSeconds = 0f;
        while (elapsedSeconds < collapseSeconds)
        {
            float progress = Mathf.Clamp01(elapsedSeconds / collapseSeconds);
            float easedProgress = 1f - (1f - progress) * (1f - progress);
            ApplyBgCollapse(easedProgress);

            yield return null;
            elapsedSeconds += Time.unscaledDeltaTime;
        }

        SetBgHeight(0f);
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

    private void CacheBgOriginalHeights()
    {
        if (elements == null)
        {
            return;
        }

        for (int index = 0; index < elements.Length; index++)
        {
            WarningElement element = elements[index];
            RectTransform bgTransform = element != null && element.bg != null
                ? element.bg.rectTransform
                : null;
            if (bgTransform != null && !element.HasBgOriginalHeight)
            {
                element.BgOriginalHeight = bgTransform.sizeDelta.y;
                element.HasBgOriginalHeight = true;
            }
        }
    }

    private void RestoreBgHeights()
    {
        CacheBgOriginalHeights();
        if (elements == null)
        {
            return;
        }

        for (int index = 0; index < elements.Length; index++)
        {
            WarningElement element = elements[index];
            RectTransform bgTransform = element != null && element.bg != null
                ? element.bg.rectTransform
                : null;
            if (bgTransform == null)
            {
                continue;
            }

            Vector2 sizeDelta = bgTransform.sizeDelta;
            sizeDelta.y = element.BgOriginalHeight;
            bgTransform.sizeDelta = sizeDelta;
        }
    }

    private void ApplyBgCollapse(float progress)
    {
        if (elements == null)
        {
            return;
        }

        for (int index = 0; index < elements.Length; index++)
        {
            WarningElement element = elements[index];
            RectTransform bgTransform = element != null && element.bg != null
                ? element.bg.rectTransform
                : null;
            if (bgTransform == null)
            {
                continue;
            }

            Vector2 sizeDelta = bgTransform.sizeDelta;
            sizeDelta.y = Mathf.Lerp(element.BgOriginalHeight, 0f, progress);
            bgTransform.sizeDelta = sizeDelta;
        }
    }

    private void SetBgHeight(float height)
    {
        if (elements == null)
        {
            return;
        }

        for (int index = 0; index < elements.Length; index++)
        {
            RectTransform bgTransform = elements[index] != null && elements[index].bg != null
                ? elements[index].bg.rectTransform
                : null;
            if (bgTransform == null)
            {
                continue;
            }

            Vector2 sizeDelta = bgTransform.sizeDelta;
            sizeDelta.y = height;
            bgTransform.sizeDelta = sizeDelta;
        }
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

    private void ApplyElementAlphas()
    {
        if (elements == null)
        {
            return;
        }

        for (int index = 0; index < elements.Length; index++)
        {
            elements[index]?.ApplyImageAlphas();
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
