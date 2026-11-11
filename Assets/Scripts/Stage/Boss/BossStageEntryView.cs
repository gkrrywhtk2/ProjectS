using TMPro;
using ProjectS.Audio;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Editable scene references for the seasonal boss entry screen.</summary>
public sealed class BossStageEntryView : MonoBehaviour
{
    [Header("Season Preview")]
    [SerializeField] private Image seasonArtwork;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text season;
    [SerializeField] private TMP_Text bestScore;
    [SerializeField] private TMP_Text damageHint;
    public TMP_Text remaindays;

    [Header("Actions")]
    [SerializeField] private Button backButton;
    [SerializeField] private Button startButton;
    [SerializeField] private PlayButtonVisual playButtonVisual;
    [SerializeField] private Button rankingButton;
    [SerializeField] private TMP_Text rankingLabel;
    [SerializeField] private Button rewardsButton;
    [SerializeField] private TMP_Text rewardsLabel;

    bool showRequested;

    void Awake()
    {
        // An inactive scene object wakes for the first time inside Show().
        // Only hide the editor preview when no explicit open was requested.
        if (!showRequested)
            gameObject.SetActive(false);
    }

    public void Show()
    {
        showRequested = true;
        gameObject.SetActive(true);
        StageMusicRouting.SetMenuMusic(this, SoundId.CombatMusic);
    }

    public void Hide()
    {
        StageMusicRouting.ClearMenuMusic(this);
        showRequested = false;
        gameObject.SetActive(false);
    }

    void OnEnable()
    {
        if (showRequested) StageMusicRouting.SetMenuMusic(this, SoundId.CombatMusic);
    }

    void OnDisable() => StageMusicRouting.ClearMenuMusic(this);

    public Image SeasonArtwork => seasonArtwork;
    public TMP_Text Title => title;
    public TMP_Text Season => season;
    public TMP_Text BestScore => bestScore;
    public TMP_Text ScoreCaption => bestScore != null
        ? bestScore.transform.parent?.Find("Text_Title (1)")?.GetComponent<TMP_Text>()
        : null;
    public TMP_Text DamageHint => damageHint;
    public TMP_Text RemainingDays => remaindays;
    public Button BackButton => backButton;
    public Button StartButton => startButton;
    public PlayButtonVisual PlayButtonVisual => playButtonVisual;
    // The edited scene has a new, visible trophy button. The older serialized
    // BossRankingButton remains in the hierarchy but is inactive.
    public Button RankingButton => transform.Find("Button_Ranking")?.GetComponent<Button>()
        ?? rankingButton;
    public TMP_Text RankingLabel => transform.Find("Button_Ranking/Text_Friends")
        ?.GetComponent<TMP_Text>() ?? rankingLabel;
    public Button RewardsButton => rewardsButton;
    public TMP_Text RewardsLabel => rewardsLabel;

    public bool HasRequiredReferences => seasonArtwork != null && title != null &&
        bestScore != null && remaindays != null && backButton != null &&
        startButton != null && RankingButton != null;
}
