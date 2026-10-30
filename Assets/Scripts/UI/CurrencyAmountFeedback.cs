using TMPro;
using UnityEngine;

public enum CurrencyKind
{
    Gold,
    Gem,
    NormalKey,
    EpicKey
}

/// <summary>Flashes owned amounts without changing their text, material or authored colors.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_Text))]
public sealed class CurrencyAmountFeedback : MonoBehaviour
{
    const float Duration = 0.9f;
    const int PulseCount = 3;

    TMP_Text label;
    CurrencyManager currency;
    CurrencyKind kind;
    bool ownedPrefixOnly;
    float strength;
    bool playing;
    float elapsed;

    public static void Bind(TMP_Text text, CurrencyManager manager, CurrencyKind currencyKind,
        bool onlyBeforeSlash = false)
    {
        if (text == null || manager == null) return;
        var feedback = text.GetComponent<CurrencyAmountFeedback>();
        if (feedback == null) feedback = text.gameObject.AddComponent<CurrencyAmountFeedback>();
        feedback.Unsubscribe();
        feedback.label = text;
        feedback.currency = manager;
        feedback.kind = currencyKind;
        feedback.ownedPrefixOnly = onlyBeforeSlash;
        if (feedback.isActiveAndEnabled) feedback.Subscribe();
    }

    void OnEnable()
    {
        label = GetComponent<TMP_Text>();
        Subscribe();
    }

    void OnDisable()
    {
        Unsubscribe();
        StopAndRestore();
    }

    void Subscribe()
    {
        if (label != null)
        {
            label.OnPreRenderText -= ApplyPulse;
            label.OnPreRenderText += ApplyPulse;
        }
        if (currency == null) return;
        currency.InsufficientCurrency -= HandleInsufficientCurrency;
        currency.InsufficientCurrency += HandleInsufficientCurrency;
    }

    void Unsubscribe()
    {
        if (label != null) label.OnPreRenderText -= ApplyPulse;
        if (currency != null) currency.InsufficientCurrency -= HandleInsufficientCurrency;
    }

    void HandleInsufficientCurrency(CurrencyKind missing)
    {
        if (missing != kind || !isActiveAndEnabled || label == null || !label.isActiveAndEnabled) return;
        StopAndRestore();
        playing = true;
    }

    void Update() => Advance(Time.unscaledDeltaTime);

    void Advance(float unscaledDeltaTime)
    {
        if (!playing) return;
        elapsed += Mathf.Max(0f, unscaledDeltaTime);
        float period = Duration / PulseCount;
        if (elapsed >= Duration)
        {
            StopAndRestore();
            return;
        }
        SetStrength(Mathf.Sin(Mathf.Repeat(elapsed, period) / period * Mathf.PI));
    }

    void SetStrength(float value)
    {
        strength = value;
        if (label != null)
        {
            label.havePropertiesChanged = true;
            label.SetVerticesDirty();
        }
    }

    void StopAndRestore()
    {
        playing = false;
        elapsed = 0f;
        SetStrength(0f);
    }

    void ApplyPulse(TMP_TextInfo info)
    {
        if (strength <= 0f) return;
        // TMP regenerates these base colors before this callback, including rich-text colors.
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo character = info.characterInfo[i];
            if (ownedPrefixOnly && character.character == '/') break;
            if (!character.isVisible) continue;
            Color32[] colors = info.meshInfo[character.materialReferenceIndex].colors32;
            for (int vertex = 0; vertex < 4; vertex++)
            {
                int index = character.vertexIndex + vertex;
                Color original = colors[index];
                // Amounts already marked red still need a visible pulse.
                float alpha = original.r > 0.8f && original.g < 0.3f && original.b < 0.3f
                    ? original.a * 0.35f : original.a;
                colors[index] = Color.Lerp(original, new Color(1f, 0f, 0f, alpha), strength);
            }
        }
    }
}
