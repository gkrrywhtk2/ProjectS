using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WaveSliderUI : MonoBehaviour
{
    public Slider slider;
    public TMP_Text count;//0/20

    [SerializeField] private MonsterManager monsterManager;
    [SerializeField] private bool hideWhenUnavailable = true;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        SubscribeMonsterManager();
        RefreshFromMonsterManager();
    }

    private void OnDisable()
    {
        if (monsterManager != null)
        {
            monsterManager.WaveProgressChanged -= Refresh;
        }
    }

    public void ApplyStage(StageSpawnProfile stageProfile)
    {
        bool hasWaveProgress = stageProfile != null && stageProfile.HasClearCondition;
        SetVisible(hasWaveProgress);
        if (!hasWaveProgress)
        {
            Refresh(0, 0, 0f);
            return;
        }

        Refresh(0, stageProfile.TargetWaveCount, 0f);
    }

    public void Refresh(int currentWave, int targetWave, float progress01)
    {
        bool hasWaveProgress = targetWave > 0;
        SetVisible(hasWaveProgress);

        if (slider != null)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = hasWaveProgress ? Mathf.Clamp01(progress01) : 0f;
        }

        if (count != null)
        {
            count.text = hasWaveProgress
                ? $"{Mathf.Clamp(currentWave, 0, targetWave)}/{targetWave}"
                : "0/0";
        }
    }

    private void RefreshFromMonsterManager()
    {
        if (monsterManager == null)
        {
            ApplyStage(null);
            return;
        }

        Refresh(
            monsterManager.CurrentStartedWave,
            monsterManager.TargetWaveCount,
            monsterManager.WaveProgress01);
    }

    private void SubscribeMonsterManager()
    {
        if (monsterManager == null)
        {
            return;
        }

        monsterManager.WaveProgressChanged -= Refresh;
        monsterManager.WaveProgressChanged += Refresh;
    }

    private void SetVisible(bool isVisible)
    {
        if (hideWhenUnavailable)
        {
            gameObject.SetActive(isVisible);
        }
    }

    private void CacheReferences()
    {
        if (monsterManager == null)
        {
            monsterManager = FindFirstObjectByType<MonsterManager>();
        }
    }
}
