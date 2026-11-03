using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

// A presentation-only variant of the stage victory. No result or reward services.
public sealed class TutorialVictoryView : MonoBehaviour
{
    [SerializeField] Animator badgeAnimator;
    [SerializeField] StageClearEffects effects;
    [SerializeField] RectTransform badge;
    [SerializeField] TMP_Text title;
    [SerializeField] CanvasGroup group;
    [SerializeField, Min(2f)] float durationSeconds = 3.2f;
    Coroutine routine;
    TaskCompletionSource<bool> completion;
    public bool IsPlaying => completion != null;

    public void Validate()
    {
        if (badgeAnimator == null || effects == null || badge == null || title == null || group == null)
            throw new InvalidOperationException("Tutorial victory bindings are incomplete.");
    }
    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
        RefreshTitle();
    }
    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
        Stop();
    }
    void LocaleChanged(Locale _) => RefreshTitle();
    void RefreshTitle()
    {
        if (title != null) title.text = TutorialText.Get("victory.title");
    }
    public Task PlayAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(); Stop();
        gameObject.SetActive(true);
        group.alpha = 1;
        badgeAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        badgeAnimator.Rebind(); badgeAnimator.Update(0);
        badgeAnimator.SetTrigger("Play");
        effects.Play(badge);
        completion = new TaskCompletionSource<bool>();
        Task task = completion.Task;
        routine = StartCoroutine(Animate(token));
        return task;
    }
    IEnumerator Animate(CancellationToken token)
    {
        float elapsed = 0;
        while (elapsed < durationSeconds && !token.IsCancellationRequested)
        {
            group.alpha = 1 - Mathf.SmoothStep(0, 1, (elapsed - durationSeconds + .3f) / .3f);
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }
        routine = null;
        var finished = completion; completion = null;
        effects.Stop(); gameObject.SetActive(false);
        if (token.IsCancellationRequested) finished?.TrySetCanceled(token);
        else finished?.TrySetResult(true);
    }
    public void Stop()
    {
        if (routine != null) { StopCoroutine(routine); routine = null; }
        var canceled = completion; completion = null;
        if (effects != null) effects.Stop();
        if (gameObject.activeSelf) gameObject.SetActive(false);
        canceled?.TrySetCanceled();
    }
}
