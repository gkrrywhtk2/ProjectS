using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;

/// <summary>Reusable score-only result, assembled from the game's downloaded Casual UI artwork.</summary>
public sealed class SeasonBossResultScoreView : MonoBehaviour
{
    public const string ResourcePath = "UI/SeasonBossResultScore";
    public TMP_Text currentCaption, currentScore, bestCaption, bestScore, newBestCaption;
    public GameObject newBestBadge;
    [SerializeField] Vector2 resultOffset = new(0f, -110f);
    readonly LocalizedString currentTitle = new("Stage", "boss.result.current");
    readonly LocalizedString bestTitle = new("Stage", "boss.result.best");
    readonly LocalizedString newBestTitle = new("Stage", "boss.result.newBest");

    void OnEnable()
    {
        currentTitle.StringChanged += SetCurrentTitle;
        bestTitle.StringChanged += SetBestTitle;
        newBestTitle.StringChanged += SetNewBestTitle;
    }

    void OnDisable()
    {
        currentTitle.StringChanged -= SetCurrentTitle;
        bestTitle.StringChanged -= SetBestTitle;
        newBestTitle.StringChanged -= SetNewBestTitle;
    }

    public void PositionAt(RectTransform rewardArea)
    {
        ((RectTransform)transform).anchoredPosition = rewardArea.anchoredPosition + resultOffset;
    }

    public void Bind(long score, long best, bool isNewBest)
    {
        currentScore.text = score.ToString("N0", ProjectSLocalization.CultureFor());
        bestScore.text = System.Math.Max(score, best).ToString("N0", ProjectSLocalization.CultureFor());
        newBestBadge.SetActive(isNewBest);
        // Binding also works on an inactive copy, before OnEnable subscribes.
        currentCaption.text = currentTitle.GetLocalizedString();
        bestCaption.text = bestTitle.GetLocalizedString();
        newBestCaption.text = newBestTitle.GetLocalizedString();
    }

    void SetCurrentTitle(string value) => currentCaption.text = value;
    void SetBestTitle(string value) => bestCaption.text = value;
    void SetNewBestTitle(string value) => newBestCaption.text = value;
}
