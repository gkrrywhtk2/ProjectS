using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class RandomSkillFrame : MonoBehaviour
{
    [Serializable]
    public class CardEffectRule
    {
        public string label;
        public Transform root;
        public TraitRank activeRank = TraitRank.Legend;

        [NonSerialized] public Vector3 referenceScale;
        [NonSerialized] public bool hasReferenceScale;
    }

    public TMP_Text title;
    public TMP_Text desc;
    public Image icon;
    public Image border;
    public Button button;
    public TMP_Text count_text;
    static readonly Color DefaultRankNormalColor = new(0.16470589f, 0.6666667f, 0.99215686f, 1f);
    static readonly Color DefaultRankRareColor = new(0f, 0.80784315f, 0.36078432f, 1f);
    static readonly Color DefaultRankEpicColor = new(0.6156863f, 0.30588236f, 1f, 1f);
    static readonly Color DefaultRankLegendColor = new(1f, 0.5019608f, 0.09803922f, 1f);
    static readonly Color DefaultRankEarnColor = Color.white;
    public Color newCountTextColor = new(1f, 0.835f, 0.29f);
    public Color nextCountTextColor = new(0.298f, 0.686f, 0.314f);
    public Color positiveHighlightColor = new(0.298f, 0.686f, 0.314f);
    public Color negativeHighlightColor = new(0.894f, 0.208f, 0.208f);
    public Color neutralHighlightColor = Color.white;
    public Image Oblique;
    public Color ObliqueColor_Normal = DefaultRankNormalColor;
    public Color ObliqueColor_Rare = DefaultRankRareColor;
    public Color ObliqueColor_Epic = DefaultRankEpicColor;
    [FormerlySerializedAs("ObliqueColor_Special")] public Color ObliqueColor_Legend = DefaultRankLegendColor;
    public Color ObliqueColor_Earn = DefaultRankEarnColor;
    [SerializeField] bool useUiBorderEffect = true;
    [SerializeField] TraitRank uiBorderEffectRank = TraitRank.Legend;
    [SerializeField] Material uiBorderEffectMaterial;
    [SerializeField] Color uiBorderEffectColor = new(1f, 0.78f, 0.22f, 0.9f);
    [SerializeField] Vector2 uiBorderEffectPadding = new(18f, 18f);
    [SerializeField] bool useCardEffects = true;
    [SerializeField] bool playChildEffectsWhilePaused = true;
    [SerializeField] bool restartChildEffectsOnInit = true;
    [SerializeField] bool fitCardEffectToFrameSize = true;
    [SerializeField] RectTransform cardEffectFitTarget;
    [SerializeField] Transform cardEffectRoot;
    [SerializeField] List<CardEffectRule> cardEffects = new();
    [SerializeField] Vector2 cardEffectReferenceFrameSize = new(186.91992f, 187.02856f);

    Animator countAnimator;
    RectTransform rectTransformCache;
    Image uiBorderEffectImage;
    Material runtimeUiBorderEffectMaterial;
    Vector2 lastAppliedFrameSize;
    readonly List<CardEffectRule> runtimeCardEffects = new();
    CardEffectRule fallbackCardEffect;
    TraitUpgradeCandidate candidate;
    SkillChoicePresentationData presentation;
    ChoiceSkillManager owner;
    bool initialized;

    void Awake()
    {
        CacheRectTransform();
        RefreshCardEffectRules();
        EnsureUiBorderEffect();

        if (button == null)
        {
            button = GetComponent<Button>();
        }

        ConfigurePauseIndependentEffects(false);
        RefreshUiBorderEffectVisibility();
        FitCardEffectToFrame();
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        CacheRectTransform();
        RefreshCardEffectRules();
        EnsureUiBorderEffect();
        RefreshCardEffectVisibility(false);
        RefreshUiBorderEffectVisibility();
        ConfigurePauseIndependentEffects(false);
        FitCardEffectToFrame();
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    public void Init(
        TraitUpgradeCandidate candidate,
        SkillChoicePresentationData presentation,
        ChoiceSkillManager owner)
    {
        this.candidate = candidate;
        this.presentation = presentation;
        this.owner = owner;
        initialized = true;

        UpdateLocalizedTexts();

        if (icon != null)
        {
            icon.sprite = presentation.Icon;
            icon.enabled = presentation.Icon != null;
        }

        if (border != null)
        {
            border.color = NormalizeColor(presentation.IconColor);
        }

        if (Oblique != null)
        {
            Oblique.color = GetObliqueColor(presentation.Rank);
        }

        if (count_text != null)
        {
            count_text.text = BuildCountText();
            ConfigureCountAnimator();
        }

        if (button != null)
        {
            button.onClick.RemoveListener(Apply);
            button.onClick.AddListener(Apply);
        }

        ConfigurePauseIndependentEffects(restartChildEffectsOnInit);
        RefreshCardEffectVisibility(restartChildEffectsOnInit);
        RefreshUiBorderEffectVisibility();
        FitCardEffectToFrame();
    }

    void LateUpdate()
    {
        UpdateUiBorderEffectTime();
        FitCardEffectToFrame();
    }

    void OnLocaleChanged(Locale locale)
    {
        if (!initialized)
            return;

        UpdateLocalizedTexts();
    }

    void UpdateLocalizedTexts()
    {
        if (title != null)
        {
            title.text = GetLocalizedString(presentation.Title);
        }

        if (desc != null)
        {
            desc.text = BuildLocalizedDescription();
        }
    }

    string BuildLocalizedDescription()
    {
        string localized = GetLocalizedString(presentation.Description);
        if (string.IsNullOrEmpty(localized) || ContainsColorTag(localized))
        {
            return localized;
        }

        IReadOnlyList<TraitHighlightValue> highlights = presentation.HighlightValues;
        if (HasHighlightValues(highlights))
        {
            return TryFormatHighlightedDescription(localized, highlights, out string formatted)
                ? formatted
                : localized;
        }

        if (string.IsNullOrEmpty(presentation.HighlightValue))
        {
            return localized;
        }

        TraitHighlightValue fallbackHighlight = new(presentation.HighlightValue, TraitHighlightTone.Positive);
        return TryFormatHighlightedDescription(localized, new[] { fallbackHighlight }, out string fallbackFormatted)
            ? fallbackFormatted
            : localized;
    }

    void OnDestroy()
    {
        if (button != null)
        {
            button.onClick.RemoveListener(Apply);
        }

        ReleaseUiBorderEffectMaterial();
    }

    void Apply()
    {
        if (owner != null)
        {
            owner.ApplyCandidate(candidate);
        }
    }

    static string GetLocalizedString(TraitLocalizationEntry entry)
    {
        if (string.IsNullOrEmpty(entry.TableKey) || string.IsNullOrEmpty(entry.Key))
        {
            return entry.Key;
        }

        return LocalizationSettings.StringDatabase.GetLocalizedString(
            entry.TableKey,
            entry.Key);
    }

    string BuildCountText()
    {
        if (candidate.IsSkillAcquire)
        {
            return ColorizeText(presentation.CountText, newCountTextColor);
        }

        int separatorIndex = presentation.CountText.LastIndexOf(" >> ");
        if (separatorIndex < 0)
        {
            return presentation.CountText;
        }

        string currentText = presentation.CountText[..separatorIndex];
        string nextText = presentation.CountText[(separatorIndex + 4)..];
        return $"{currentText} {ColorizeText($">> {nextText}", nextCountTextColor)}";
    }

    static string ColorizeText(string text, Color color)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";
    }

    static bool ContainsColorTag(string text)
    {
        return text.IndexOf("<color", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool HasHighlightValues(IReadOnlyList<TraitHighlightValue> highlights)
    {
        if (highlights == null || highlights.Count == 0)
        {
            return false;
        }

        for (int index = 0; index < highlights.Count; index++)
        {
            if (!string.IsNullOrEmpty(highlights[index].Value))
            {
                return true;
            }
        }

        return false;
    }

    bool TryFormatHighlightedDescription(
        string localized,
        IReadOnlyList<TraitHighlightValue> highlights,
        out string formatted)
    {
        formatted = localized;

        if (!TryGetSequentialPlaceholderCount(localized, out int placeholderCount)
            || placeholderCount != highlights.Count)
        {
            return false;
        }

        object[] args = new object[highlights.Count];
        for (int index = 0; index < highlights.Count; index++)
        {
            string value = highlights[index].Value;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            args[index] = ColorizeText(value, GetHighlightColor(highlights[index].Tone));
        }

        try
        {
            formatted = string.Format(localized, args);
            return true;
        }
        catch (FormatException)
        {
            formatted = localized;
            return false;
        }
    }

    static bool TryGetSequentialPlaceholderCount(string text, out int count)
    {
        count = 0;
        bool[] found = null;

        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] != '{')
            {
                continue;
            }

            if (index + 1 < text.Length && text[index + 1] == '{')
            {
                index++;
                continue;
            }

            int cursor = index + 1;
            int placeholderIndex = 0;
            bool hasDigit = false;
            while (cursor < text.Length && char.IsDigit(text[cursor]))
            {
                hasDigit = true;
                placeholderIndex = placeholderIndex * 10 + (text[cursor] - '0');
                cursor++;
            }

            if (!hasDigit)
            {
                return false;
            }

            if (cursor >= text.Length || (text[cursor] != '}' && text[cursor] != ':' && text[cursor] != ','))
            {
                return false;
            }

            while (cursor < text.Length && text[cursor] != '}')
            {
                cursor++;
            }

            if (cursor >= text.Length)
            {
                return false;
            }

            found ??= new bool[Mathf.Max(placeholderIndex + 1, 4)];
            if (placeholderIndex >= found.Length)
            {
                Array.Resize(ref found, placeholderIndex + 1);
            }

            found[placeholderIndex] = true;
            index = cursor;
        }

        if (found == null)
        {
            return false;
        }

        for (int index = 0; index < found.Length; index++)
        {
            if (!found[index])
            {
                continue;
            }

            count = index + 1;
        }

        for (int index = 0; index < count; index++)
        {
            if (!found[index])
            {
                return false;
            }
        }

        return count > 0;
    }

    Color GetHighlightColor(TraitHighlightTone tone)
    {
        return NormalizeColor(tone switch
        {
            TraitHighlightTone.Negative => negativeHighlightColor,
            TraitHighlightTone.Neutral => neutralHighlightColor,
            _ => positiveHighlightColor
        });
    }

    Color GetObliqueColor(TraitRank rank)
    {
        return NormalizeColor(rank switch
        {
            TraitRank.Rare => ObliqueColor_Rare,
            TraitRank.Epic => ObliqueColor_Epic,
            TraitRank.Legend => ObliqueColor_Legend,
            TraitRank.Earn => ObliqueColor_Earn,
            _ => ObliqueColor_Normal
        });
    }

    void ConfigureCountAnimator()
    {
        if (countAnimator == null)
        {
            countAnimator = count_text.GetComponentInParent<Animator>();
        }

        if (countAnimator != null)
        {
            countAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
    }

    void ConfigurePauseIndependentEffects(bool restartParticles)
    {
        if (!useCardEffects || !playChildEffectsWhilePaused)
        {
            return;
        }

        ParticleSystem[] particleSystems = GetComponentsInChildren<ParticleSystem>(true);
        for (int index = 0; index < particleSystems.Length; index++)
        {
            ParticleSystem particleSystem = particleSystems[index];
            ParticleSystem.MainModule main = particleSystem.main;
            main.useUnscaledTime = true;

            if (restartParticles && particleSystem.gameObject.activeInHierarchy)
            {
                particleSystem.Clear(true);
                particleSystem.Play(true);
            }
        }

        Animator[] animators = GetComponentsInChildren<Animator>(true);
        for (int index = 0; index < animators.Length; index++)
        {
            animators[index].updateMode = AnimatorUpdateMode.UnscaledTime;
        }
    }

    void EnsureUiBorderEffect()
    {
        if (uiBorderEffectImage == null)
        {
            Transform existing = transform.Find("UIBorderEffect_Special");
            if (existing != null)
            {
                uiBorderEffectImage = existing.GetComponent<Image>();
            }
        }

        if (uiBorderEffectImage == null)
        {
            GameObject effectObject = new("UIBorderEffect_Special", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            effectObject.transform.SetParent(transform, false);
            uiBorderEffectImage = effectObject.GetComponent<Image>();
        }

        RectTransform effectRect = uiBorderEffectImage.rectTransform;
        effectRect.anchorMin = Vector2.zero;
        effectRect.anchorMax = Vector2.one;
        effectRect.anchoredPosition = Vector2.zero;
        effectRect.sizeDelta = uiBorderEffectPadding;
        effectRect.localScale = Vector3.one;
        effectRect.SetAsFirstSibling();

        uiBorderEffectImage.raycastTarget = false;
        uiBorderEffectImage.color = uiBorderEffectColor;
        uiBorderEffectImage.material = GetUiBorderEffectMaterial();

        if (border != null && border.sprite != null)
        {
            uiBorderEffectImage.sprite = border.sprite;
            uiBorderEffectImage.type = border.type;
            uiBorderEffectImage.pixelsPerUnitMultiplier = border.pixelsPerUnitMultiplier;
        }
        else
        {
            uiBorderEffectImage.type = Image.Type.Simple;
        }

        if (uiBorderEffectImage.type == Image.Type.Sliced)
        {
            uiBorderEffectImage.fillCenter = false;
        }
    }

    Material GetUiBorderEffectMaterial()
    {
        if (runtimeUiBorderEffectMaterial != null)
        {
            runtimeUiBorderEffectMaterial.SetColor("_EffectColor", uiBorderEffectColor);
            runtimeUiBorderEffectMaterial.SetFloat("_ManualTime", Time.unscaledTime);
            return runtimeUiBorderEffectMaterial;
        }

        Material sourceMaterial = uiBorderEffectMaterial != null
            ? uiBorderEffectMaterial
            : Resources.Load<Material>("CardBorderFlow_UIMat");

        if (sourceMaterial != null)
        {
            runtimeUiBorderEffectMaterial = new Material(sourceMaterial);
        }
        else
        {
            Shader shader = Shader.Find("ProjectS/UI/Card Border Flow");
            if (shader != null)
            {
                runtimeUiBorderEffectMaterial = new Material(shader);
            }
        }

        if (runtimeUiBorderEffectMaterial != null)
        {
            runtimeUiBorderEffectMaterial.SetColor("_EffectColor", uiBorderEffectColor);
            runtimeUiBorderEffectMaterial.SetFloat("_ManualTime", Time.unscaledTime);
        }

        return runtimeUiBorderEffectMaterial;
    }

    void UpdateUiBorderEffectTime()
    {
        if (runtimeUiBorderEffectMaterial != null)
        {
            runtimeUiBorderEffectMaterial.SetFloat("_ManualTime", Time.unscaledTime);
        }
    }

    void ReleaseUiBorderEffectMaterial()
    {
        if (runtimeUiBorderEffectMaterial == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(runtimeUiBorderEffectMaterial);
        }
        else
        {
            DestroyImmediate(runtimeUiBorderEffectMaterial);
        }

        runtimeUiBorderEffectMaterial = null;
    }

    void RefreshUiBorderEffectVisibility()
    {
        EnsureUiBorderEffect();

        if (uiBorderEffectImage == null)
        {
            return;
        }

        bool shouldShow = useUiBorderEffect && initialized && presentation.Rank == uiBorderEffectRank;
        if (uiBorderEffectImage.gameObject.activeSelf != shouldShow)
        {
            uiBorderEffectImage.gameObject.SetActive(shouldShow);
        }
    }

    void FitCardEffectToFrame()
    {
        if (!useCardEffects || !fitCardEffectToFrameSize)
        {
            return;
        }

        CacheRectTransform();
        RefreshCardEffectRules();

        RectTransform fitTarget = GetCardEffectFitTarget();
        if (fitTarget == null || runtimeCardEffects.Count == 0)
        {
            return;
        }

        Vector2 frameSize = fitTarget.rect.size;
        if (frameSize.x <= 0f || frameSize.y <= 0f)
        {
            return;
        }

        if (lastAppliedFrameSize == frameSize)
        {
            return;
        }

        Vector2 referenceSize = cardEffectReferenceFrameSize;
        if (referenceSize.x <= 0f || referenceSize.y <= 0f)
        {
            referenceSize = frameSize;
        }

        for (int index = 0; index < runtimeCardEffects.Count; index++)
        {
            CardEffectRule effect = runtimeCardEffects[index];
            if (effect.root == null)
            {
                continue;
            }

            CacheCardEffectReferenceScale(effect);

            float scaleX = frameSize.x / referenceSize.x;
            float scaleY = frameSize.y / referenceSize.y;

            effect.root.localScale = new Vector3(
                effect.referenceScale.x * scaleX,
                effect.referenceScale.y * scaleY,
                effect.referenceScale.z);
        }

        lastAppliedFrameSize = frameSize;
    }

    void CacheRectTransform()
    {
        if (rectTransformCache == null)
        {
            rectTransformCache = GetComponent<RectTransform>();
        }

        if (cardEffectFitTarget == null)
        {
            Transform skillFrame = transform.Find("SkillFrame_Purple");
            if (skillFrame == null)
            {
                skillFrame = FindChildRecursive(transform, "SkillFrame_Purple");
            }

            if (skillFrame != null)
            {
                cardEffectFitTarget = skillFrame.GetComponent<RectTransform>();
            }
        }
    }

    RectTransform GetCardEffectFitTarget()
    {
        if (cardEffectFitTarget != null)
        {
            return cardEffectFitTarget;
        }

        CacheRectTransform();
        return cardEffectFitTarget != null ? cardEffectFitTarget : rectTransformCache;
    }

    void RefreshCardEffectRules()
    {
        runtimeCardEffects.Clear();

        if (cardEffects != null)
        {
            for (int index = 0; index < cardEffects.Count; index++)
            {
                CardEffectRule effect = cardEffects[index];
                if (effect == null || effect.root == null)
                {
                    continue;
                }

                runtimeCardEffects.Add(effect);
                CacheCardEffectReferenceScale(effect);
            }
        }

        if (runtimeCardEffects.Count > 0)
        {
            return;
        }

        if (cardEffectRoot == null)
        {
            cardEffectRoot = transform.Find("CardVFX");
        }

        if (cardEffectRoot == null)
        {
            cardEffectRoot = FindChildRecursive(transform, "CardVFX");
        }

        if (cardEffectRoot == null)
        {
            return;
        }

        fallbackCardEffect ??= new CardEffectRule
        {
            label = "Legend",
            activeRank = TraitRank.Legend
        };
        if (fallbackCardEffect.root != cardEffectRoot)
        {
            fallbackCardEffect.hasReferenceScale = false;
        }

        fallbackCardEffect.root = cardEffectRoot;
        runtimeCardEffects.Add(fallbackCardEffect);
        CacheCardEffectReferenceScale(fallbackCardEffect);
    }

    static void CacheCardEffectReferenceScale(CardEffectRule effect)
    {
        if (effect == null || effect.hasReferenceScale || effect.root == null)
        {
            return;
        }

        effect.referenceScale = effect.root.localScale;
        effect.hasReferenceScale = true;
    }

    void RefreshCardEffectVisibility(bool restartParticles)
    {
        RefreshCardEffectRules();

        if (!useCardEffects)
        {
            SetCardEffectsActive(false);
            return;
        }

        for (int index = 0; index < runtimeCardEffects.Count; index++)
        {
            CardEffectRule effect = runtimeCardEffects[index];
            if (effect.root == null)
            {
                continue;
            }

            bool shouldShow = initialized && presentation.Rank == effect.activeRank;
            if (effect.root.gameObject.activeSelf != shouldShow)
            {
                effect.root.gameObject.SetActive(shouldShow);
            }

            if (shouldShow && restartParticles)
            {
                RestartParticles(effect.root);
            }
        }
    }

    void SetCardEffectsActive(bool active)
    {
        for (int index = 0; index < runtimeCardEffects.Count; index++)
        {
            CardEffectRule effect = runtimeCardEffects[index];
            if (effect.root != null && effect.root.gameObject.activeSelf != active)
            {
                effect.root.gameObject.SetActive(active);
            }
        }

        if (cardEffectRoot != null && cardEffectRoot.gameObject.activeSelf != active)
        {
            cardEffectRoot.gameObject.SetActive(active);
        }
    }

    static void RestartParticles(Transform root)
    {
        ParticleSystem[] particleSystems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int index = 0; index < particleSystems.Length; index++)
        {
            ParticleSystem particleSystem = particleSystems[index];
            if (!particleSystem.gameObject.activeInHierarchy)
            {
                continue;
            }

            particleSystem.Clear(true);
            particleSystem.Play(true);
        }
    }

    static Transform FindChildRecursive(Transform root, string childName)
    {
        for (int index = 0; index < root.childCount; index++)
        {
            Transform child = root.GetChild(index);
            if (child.name == childName)
            {
                return child;
            }

            Transform nested = FindChildRecursive(child, childName);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    static Color NormalizeColor(Color color)
    {
        if (color == default)
        {
            return Color.white;
        }

        if (color.a <= 0f)
        {
            color.a = 1f;
        }

        return color;
    }
}
