using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WaveSliderUI : MonoBehaviour
{
    public Slider slider;
    public TMP_Text count;//0/20
    public RectTransform markerRoot;
    public Image markerIcon;//marker
    public Sprite eliteMonsterSprite;
    public Sprite bossMonsterSprite;

    [SerializeField] private MonsterManager monsterManager;
    [SerializeField] private bool hideWhenUnavailable = true;

    private readonly List<Image> spawnedMarkers = new();
    bool externalProgress;
    Vector2 originalMarkerPosition, originalMarkerMin, originalMarkerMax, originalMarkerPivot;
    Sprite originalMarkerSprite;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (externalProgress) return;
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
        if (externalProgress) return;
        ClearMarkers();

        bool hasWaveProgress = stageProfile != null
            && stageProfile.PlayMode == StagePlayMode.WaveSurvival;
        SetVisible(hasWaveProgress);
        if (!hasWaveProgress)
        {
            Refresh(0, 0, 0f);
            return;
        }

        Refresh(0, stageProfile.TargetWaveCount, 0f);
        RefreshMarkers(stageProfile);
    }

    public void Refresh(int currentWave, int targetWave, float progress01)
    {
        bool hasWaveProgress = targetWave > 0;
        SetVisible(hasWaveProgress);

        if (slider != null)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = hasWaveProgress ? Mathf.Clamp(progress01, 0f, 0.99f) : 0f;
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

    public void BindTutorialProgress()
    {
        if (externalProgress) return;
        externalProgress = true;
        if (monsterManager != null) monsterManager.WaveProgressChanged -= Refresh;
        foreach (var marker in spawnedMarkers) if (marker != null) marker.gameObject.SetActive(false);
        if (markerIcon != null && markerIcon.gameObject.scene.IsValid())
        {
            var rect = markerIcon.rectTransform;
            originalMarkerPosition = rect.anchoredPosition; originalMarkerMin = rect.anchorMin;
            originalMarkerMax = rect.anchorMax; originalMarkerPivot = rect.pivot; originalMarkerSprite = markerIcon.sprite;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f); rect.anchoredPosition = Vector2.zero;
            markerIcon.sprite = bossMonsterSprite; markerIcon.gameObject.SetActive(true);
        }
        Refresh(0, 5, 0);
    }

    public void UnbindTutorialProgress()
    {
        if (!externalProgress) return;
        externalProgress = false;
        if (markerIcon != null && markerIcon.gameObject.scene.IsValid())
        {
            var rect = markerIcon.rectTransform;
            rect.anchorMin = originalMarkerMin; rect.anchorMax = originalMarkerMax;
            rect.pivot = originalMarkerPivot; rect.anchoredPosition = originalMarkerPosition;
            markerIcon.sprite = originalMarkerSprite; markerIcon.gameObject.SetActive(false);
        }
        foreach (var marker in spawnedMarkers) if (marker != null) marker.gameObject.SetActive(true);
        if (isActiveAndEnabled) { SubscribeMonsterManager(); RefreshFromMonsterManager(); }
    }

    private void SetVisible(bool isVisible)
    {
        if (hideWhenUnavailable)
        {
            gameObject.SetActive(isVisible);
        }
    }

    private void RefreshMarkers(StageSpawnProfile stageProfile)
    {
        if (stageProfile?.WaveEvents == null || stageProfile.TargetWaveCount <= 0)
        {
            return;
        }

        CacheMarkerRoot();
        if (markerRoot == null || markerIcon == null)
        {
            return;
        }

        Canvas.ForceUpdateCanvases();
        HideMarkerTemplateIfSceneObject();

        Dictionary<int, int> markerCountsByWave = new();
        for (int index = 0; index < stageProfile.WaveEvents.Count; index++)
        {
            StageWaveSpawnEvent waveEvent = stageProfile.WaveEvents[index];
            if (waveEvent == null)
            {
                continue;
            }

            Sprite markerSprite = GetMarkerSprite(waveEvent.EventType);
            if (markerSprite == null)
            {
                continue;
            }

            int triggerWave = Mathf.Clamp(waveEvent.TriggerWave, 1, stageProfile.TargetWaveCount);
            int markerCountInWave = markerCountsByWave.TryGetValue(triggerWave, out int countForWave)
                ? countForWave
                : 0;
            markerCountsByWave[triggerWave] = markerCountInWave + 1;

            CreateMarker(markerSprite, triggerWave, stageProfile.TargetWaveCount, markerCountInWave);
        }
    }

    private void CreateMarker(Sprite markerSprite, int triggerWave, int targetWaveCount, int markerCountInWave)
    {
        Image marker = Instantiate(markerIcon, markerRoot);
        marker.gameObject.SetActive(true);
        marker.sprite = markerSprite;
        marker.enabled = true;
        marker.preserveAspect = true;

        RectTransform markerTransform = marker.rectTransform;
        markerTransform.anchorMin = new Vector2(0.5f, 0f);
        markerTransform.anchorMax = new Vector2(0.5f, 0f);
        markerTransform.pivot = new Vector2(0.5f, 0.5f);

        float normalizedY = Mathf.Clamp01(triggerWave / (float)Mathf.Max(1, targetWaveCount));
        float rootHeight = GetMarkerRootHeight();
        float markerY = rootHeight * normalizedY;
        float markerX = GetMarkerHorizontalOffset(markerCountInWave);
        markerTransform.anchoredPosition = new Vector2(markerX, markerY);

        spawnedMarkers.Add(marker);
    }

    private static float GetMarkerHorizontalOffset(int markerCountInWave)
    {
        if (markerCountInWave <= 0)
        {
            return 0f;
        }

        int direction = markerCountInWave % 2 == 0 ? -1 : 1;
        int step = markerCountInWave / 2 + 1;
        return direction * step * 18f;
    }

    private float GetMarkerRootHeight()
    {
        if (markerRoot == null)
        {
            return 0f;
        }

        float height = markerRoot.rect.height;
        if (height > 0f)
        {
            return height;
        }

        return Mathf.Abs(markerRoot.sizeDelta.y);
    }

    private Sprite GetMarkerSprite(StageSpawnEventType eventType)
    {
        return eventType switch
        {
            StageSpawnEventType.SpecialMonster => eliteMonsterSprite,
            StageSpawnEventType.BossMonster => bossMonsterSprite,
            _ => null
        };
    }

    private void ClearMarkers()
    {
        for (int index = spawnedMarkers.Count - 1; index >= 0; index--)
        {
            Image marker = spawnedMarkers[index];
            if (marker != null)
            {
                Destroy(marker.gameObject);
            }
        }

        spawnedMarkers.Clear();
    }

    private void CacheMarkerRoot()
    {
        if (markerRoot != null)
        {
            return;
        }

        if (slider != null && slider.fillRect != null)
        {
            markerRoot = slider.fillRect.parent as RectTransform;
        }
    }

    private void HideMarkerTemplateIfSceneObject()
    {
        if (markerIcon != null && markerIcon.transform.IsChildOf(transform))
        {
            markerIcon.gameObject.SetActive(false);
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
