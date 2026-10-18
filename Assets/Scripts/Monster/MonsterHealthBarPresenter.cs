using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class MonsterHealthBarPresenter : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Monster_Health monsterHealth;
    [SerializeField] private MonsterVisual monsterVisual;
    [SerializeField] private Canvas sliderRootPrefab;

    [Header("Layout")]
    [SerializeField] private bool positionFromSpriteBounds = true;
    [FormerlySerializedAs("eliteTopWorldOffset")]
    [SerializeField, Min(0f)] private float topWorldOffset = 0.12f;
    [FormerlySerializedAs("eliteTopLocalPosition")]
    [SerializeField] private Vector3 topLocalPosition = new(0f, 1.05f, 0f);
    [FormerlySerializedAs("eliteTopLocalScale")]
    [SerializeField] private Vector3 topLocalScale = new(0.01f, 0.01f, 0.01f);
    [SerializeField] private bool faceMainCamera = true;
    [SerializeField] private string sortingLayerName = "UI";
    [SerializeField] private int sortingOrder = 20;

    private Canvas sliderRootInstance;
    private Slider healthSlider;
    private Monster_Health subscribedHealth;
    private MonsterData.HealthBarType currentHealthBarType = MonsterData.HealthBarType.None;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnDisable()
    {
        UnsubscribeHealth();
        SetSliderVisible(false);
    }

    private void OnDestroy()
    {
        UnsubscribeHealth();
    }

    public void Initialize(MonsterData monsterData, Monster_Health health, MonsterVisual visual)
    {
        monsterHealth = health != null ? health : monsterHealth;
        monsterVisual = visual != null ? visual : monsterVisual;
        CacheReferences();

        currentHealthBarType = monsterData != null
            ? monsterData.MonsterHealthBarType
            : MonsterData.HealthBarType.None;

        if (!ShouldShowHealthBar(currentHealthBarType))
        {
            UnsubscribeHealth();
            SetSliderVisible(false);
            return;
        }

        if (!EnsureSliderInstance())
        {
            return;
        }

        ApplyLayout();
        ConfigureCanvasSorting();
        ConfigureSlider();
        SubscribeHealth(monsterHealth);
        RefreshSlider();
        SetSliderVisible(true);
    }

    public void HideForScoreBoss()
    {
        SetSliderVisible(false);
    }

    private void LateUpdate()
    {
        if (sliderRootInstance == null || !sliderRootInstance.gameObject.activeSelf)
        {
            return;
        }

        ApplyLayout();
        FaceCameraIfNeeded();
    }

    private void CacheReferences()
    {
        if (monsterHealth == null)
        {
            monsterHealth = GetComponentInChildren<Monster_Health>(true);
        }

        if (monsterVisual == null)
        {
            monsterVisual = GetComponentInChildren<MonsterVisual>(true);
        }

        if (sliderRootPrefab == null && monsterVisual != null)
        {
            sliderRootPrefab = monsterVisual.SliderRoot;
        }
    }

    private bool EnsureSliderInstance()
    {
        if (sliderRootInstance != null)
        {
            return true;
        }

        Canvas source = sliderRootPrefab != null ? sliderRootPrefab : monsterVisual?.SliderRoot;
        if (source == null)
        {
            Debug.LogWarning($"[MonsterHealthBarPresenter] SliderRoot prefab is missing on {name}.", this);
            return false;
        }

        bool sourceBelongsToThisMonster = source.transform == transform || source.transform.IsChildOf(transform);
        sliderRootInstance = sourceBelongsToThisMonster
            ? source
            : Instantiate(source, transform, false);

        if (!sliderRootInstance.transform.IsChildOf(transform))
        {
            sliderRootInstance.transform.SetParent(transform, false);
        }

        sliderRootInstance.name = source.name;
        healthSlider = sliderRootInstance.GetComponentInChildren<Slider>(true);
        DisableRaycastTargets();

        return healthSlider != null;
    }

    private void ConfigureCanvasSorting()
    {
        if (sliderRootInstance == null)
        {
            return;
        }

        sliderRootInstance.renderMode = RenderMode.WorldSpace;
        sliderRootInstance.overrideSorting = true;
        sliderRootInstance.sortingOrder = sortingOrder;

        if (!string.IsNullOrWhiteSpace(sortingLayerName))
        {
            sliderRootInstance.sortingLayerName = sortingLayerName;
        }

        if (sliderRootInstance.worldCamera == null)
        {
            sliderRootInstance.worldCamera = Camera.main;
        }
    }

    private void ConfigureSlider()
    {
        if (healthSlider == null)
        {
            return;
        }

        healthSlider.minValue = 0f;
        healthSlider.maxValue = 1f;
        healthSlider.wholeNumbers = false;
        healthSlider.interactable = false;
    }

    private void ApplyLayout()
    {
        if (sliderRootInstance == null)
        {
            return;
        }

        Transform sliderTransform = sliderRootInstance.transform;
        if (TryGetBoundsPosition(out Vector3 worldPosition))
        {
            sliderTransform.position = worldPosition;
        }
        else
        {
            sliderTransform.localPosition = GetLocalPosition();
        }

        sliderTransform.localScale = GetLocalScale();

        if (!faceMainCamera)
        {
            sliderTransform.localRotation = Quaternion.identity;
        }
    }

    private void FaceCameraIfNeeded()
    {
        if (!faceMainCamera || sliderRootInstance == null)
        {
            return;
        }

        Camera targetCamera = sliderRootInstance.worldCamera != null
            ? sliderRootInstance.worldCamera
            : Camera.main;
        if (targetCamera != null)
        {
            sliderRootInstance.transform.rotation = targetCamera.transform.rotation;
        }
    }

    private Vector3 GetLocalPosition()
    {
        return topLocalPosition;
    }

    private bool TryGetBoundsPosition(out Vector3 worldPosition)
    {
        if (!positionFromSpriteBounds
            || monsterVisual == null
            || !monsterVisual.TryGetVisualBounds(out Bounds bounds))
        {
            worldPosition = default;
            return false;
        }

        worldPosition = new Vector3(
            bounds.center.x,
            bounds.max.y + GetWorldOffset(),
            transform.position.z);
        return true;
    }

    private float GetWorldOffset()
    {
        return topWorldOffset;
    }

    private Vector3 GetLocalScale()
    {
        return topLocalScale;
    }

    private void SubscribeHealth(Monster_Health health)
    {
        if (subscribedHealth == health)
        {
            return;
        }

        UnsubscribeHealth();
        subscribedHealth = health;
        if (subscribedHealth != null)
        {
            subscribedHealth.HealthChanged += HandleHealthChanged;
        }
    }

    private void UnsubscribeHealth()
    {
        if (subscribedHealth != null)
        {
            subscribedHealth.HealthChanged -= HandleHealthChanged;
            subscribedHealth = null;
        }
    }

    private void HandleHealthChanged(Monster_Health health)
    {
        RefreshSlider();
    }

    private void RefreshSlider()
    {
        if (healthSlider == null || monsterHealth == null)
        {
            return;
        }

        healthSlider.value = Mathf.Clamp01(monsterHealth.HealthNormalized);
    }

    private void SetSliderVisible(bool visible)
    {
        if (sliderRootInstance != null)
        {
            sliderRootInstance.gameObject.SetActive(visible);
        }
    }

    private void DisableRaycastTargets()
    {
        if (sliderRootInstance == null)
        {
            return;
        }

        GraphicRaycaster raycaster = sliderRootInstance.GetComponent<GraphicRaycaster>();
        if (raycaster != null)
        {
            raycaster.enabled = false;
        }

        Graphic[] graphics = sliderRootInstance.GetComponentsInChildren<Graphic>(true);
        for (int index = 0; index < graphics.Length; index++)
        {
            graphics[index].raycastTarget = false;
        }
    }

    private static bool ShouldShowHealthBar(MonsterData.HealthBarType healthBarType)
    {
        return healthBarType == MonsterData.HealthBarType.Top;
    }
}
