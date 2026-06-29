using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HeroInGameLevel : MonoBehaviour
{
    const int MinLevel = 0;
    const int MaxLevel = 20;
    const float DefaultMaxExp = 100f;

    static HeroInGameLevel instance;

    public Slider ingameLevelSlider;
    public int nowLevel = MinLevel;
    public float nowExp;
    public float maxExp = DefaultMaxExp;

    [SerializeField] private ChoiceSkillManager choiceSkillManager;
    [SerializeField] private bool triggerChoiceEventOnLevelUp = true;
    [SerializeField] private float[] requiredExpByLevel =
    {
        100f, 130f, 160f, 190f, 220f,
        260f, 300f, 340f, 390f, 440f,
        500f, 560f, 630f, 700f, 780f,
        860f, 950f, 1050f, 1160f, 1280f
    };
    public TMP_Text nowLevelText;

    private bool isWaitingForLevelUpChoice;

    public event Action<int> LevelUp;

    private void Awake()
    {
        instance = this;
        CacheReferences();
        ResetRuntimeState();
    }

    private void OnEnable()
    {
        instance = this;
        CacheReferences();
        RefreshPresentation();
    }

    private void OnDestroy()
    {
        UnsubscribeChoiceEvent();

        if (instance == this)
        {
            instance = null;
        }
    }

    private void OnValidate()
    {
        nowLevel = Mathf.Clamp(nowLevel, MinLevel, MaxLevel);
        nowExp = Mathf.Max(0f, nowExp);
        ValidateRequiredExpTable();
        maxExp = GetRequiredExpForNextLevel();
        RefreshPresentation();
    }

    public static void AddExpToCurrentHero(float exp)
    {
        HeroInGameLevel target = GetOrCreateInstance();
        target.AddExp(exp);
    }

    public void AddExp(float exp)
    {
        if (exp <= 0f || IsMaxLevel())
        {
            RefreshPresentation();
            return;
        }

        if (isWaitingForLevelUpChoice)
        {
            return;
        }

        nowExp += exp;

        if (nowExp >= maxExp)
        {
            nowExp = maxExp;
            RefreshPresentation();
            BeginLevelUpChoice();
            return;
        }

        RefreshPresentation();
    }

    public void ResetRuntimeState()
    {
        nowLevel = MinLevel;
        nowExp = 0f;
        maxExp = GetRequiredExpForNextLevel();
        isWaitingForLevelUpChoice = false;
        UnsubscribeChoiceEvent();
        RefreshPresentation();
    }

    private void BeginLevelUpChoice()
    {
        if (IsMaxLevel())
        {
            nowExp = maxExp;
            return;
        }

        if (!triggerChoiceEventOnLevelUp)
        {
            CompletePendingLevelUp();
            return;
        }

        isWaitingForLevelUpChoice = true;
        TriggerChoiceEvent();
    }

    private void CompletePendingLevelUp()
    {
        UnsubscribeChoiceEvent();

        if (!isWaitingForLevelUpChoice && triggerChoiceEventOnLevelUp)
        {
            return;
        }

        isWaitingForLevelUpChoice = false;
        nowLevel = Mathf.Min(nowLevel + 1, MaxLevel);

        if (IsMaxLevel())
        {
            nowExp = maxExp;
        }
        else
        {
            maxExp = GetRequiredExpForNextLevel();
            nowExp = 0f;
        }

        LevelUp?.Invoke(nowLevel);
        RefreshPresentation();
    }

    private void TriggerChoiceEvent()
    {
        CacheReferences();

        if (choiceSkillManager == null)
        {
            Debug.LogWarning("[HeroInGameLevel] ChoiceSkillManager reference is missing.", this);
            CompletePendingLevelUp();
            return;
        }

        choiceSkillManager.ChoiceEventClosed -= CompletePendingLevelUp;
        choiceSkillManager.ChoiceEventClosed += CompletePendingLevelUp;
        choiceSkillManager.GenerateChoiceFrames();
    }

    private void UnsubscribeChoiceEvent()
    {
        if (choiceSkillManager != null)
        {
            choiceSkillManager.ChoiceEventClosed -= CompletePendingLevelUp;
        }
    }

    private void RefreshPresentation()
    {
        RefreshSlider();
        RefreshLevelText();
    }

    private void RefreshSlider()
    {
        if (ingameLevelSlider == null)
        {
            return;
        }

        ingameLevelSlider.minValue = 0f;
        ingameLevelSlider.maxValue = 1f;
        ingameLevelSlider.value = IsMaxLevel() ? ingameLevelSlider.maxValue : maxExp > 0f ? Mathf.Clamp01(nowExp / maxExp) : 0f;
    }

    private float GetRequiredExpForNextLevel()
    {
        ValidateRequiredExpTable();

        if (requiredExpByLevel == null || requiredExpByLevel.Length == 0)
        {
            return DefaultMaxExp;
        }

        int tableIndex = Mathf.Clamp(nowLevel, 0, requiredExpByLevel.Length - 1);
        return Mathf.Max(1f, requiredExpByLevel[tableIndex]);
    }

    private void ValidateRequiredExpTable()
    {
        if (requiredExpByLevel == null || requiredExpByLevel.Length == 0)
        {
            requiredExpByLevel = new[] { DefaultMaxExp };
            return;
        }

        for (int index = 0; index < requiredExpByLevel.Length; index++)
        {
            requiredExpByLevel[index] = Mathf.Max(1f, requiredExpByLevel[index]);
        }
    }

    private void RefreshLevelText()
    {
        if (nowLevelText == null)
        {
            return;
        }

        nowLevelText.text = $"{nowLevel} / {MaxLevel}";
    }
    private bool IsMaxLevel()
    {
        return nowLevel >= MaxLevel;
    }

    private void CacheReferences()
    {
        if (ingameLevelSlider == null)
        {
            ingameLevelSlider = GetComponentInChildren<Slider>(true);
        }

        if (choiceSkillManager == null)
        {
            choiceSkillManager = FindSceneObjectOfType<ChoiceSkillManager>();
        }
    }

    private static HeroInGameLevel GetOrCreateInstance()
    {
        if (instance != null)
        {
            return instance;
        }

        instance = FindSceneObjectOfType<HeroInGameLevel>();
        if (instance != null)
        {
            return instance;
        }

        GameObject levelObject = new GameObject(nameof(HeroInGameLevel));
        instance = levelObject.AddComponent<HeroInGameLevel>();
        return instance;
    }

    private static T FindSceneObjectOfType<T>() where T : MonoBehaviour
    {
        T activeObject = FindFirstObjectByType<T>();
        if (activeObject != null)
        {
            return activeObject;
        }

        T[] objects = Resources.FindObjectsOfTypeAll<T>();
        foreach (T target in objects)
        {
            if (target != null && target.gameObject.scene.IsValid())
            {
                return target;
            }
        }

        return null;
    }
}
