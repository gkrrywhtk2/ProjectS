using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class UserIcon : MonoBehaviour,
    IPointerClickHandler,
    IPointerDownHandler,
    IPointerUpHandler,
    IPointerExitHandler
{
    [SerializeField] private ProfileIconDefinitionSO definition;

    public Image mainColor;
    public Image mainIcon;
    public Image border;
    public Image checkkk;
    public GameObject locked;
    [SerializeField] private GameObject selectedVisual;

    [Header("Touch Feedback")]
    [SerializeField] private Color pressedTint = new(0.72f, 0.72f, 0.72f, 1f);
    [SerializeField, Min(0f)] private float tintInDuration = 0.06f;
    [SerializeField, Min(0f)] private float tintOutDuration = 0.1f;

    public ProfileIconDefinitionSO Definition => definition;
    public bool IsUnlocked { get; private set; }
    public bool IsEquipped { get; private set; }
    public bool IsSelected { get; private set; }
    bool hasAppliedDefinition;

    public event Action<UserIcon> Clicked;

    void Awake()
    {
        CacheVisualReferences();
        ApplyDefinitionIfNeeded();
    }

    public void ApplyDefinition()
    {
        if (definition != null)
        {
            definition.ApplyTo(this);
            hasAppliedDefinition = true;
        }
    }

    public void SetDefinition(ProfileIconDefinitionSO nextDefinition)
    {
        if (definition == nextDefinition && hasAppliedDefinition)
        {
            return;
        }

        definition = nextDefinition;
        ApplyDefinition();
    }

    void ApplyDefinitionIfNeeded()
    {
        if (!hasAppliedDefinition)
        {
            ApplyDefinition();
        }
    }

    public void SetState(bool isUnlocked, bool isEquipped, bool isSelected)
    {
        CacheVisualReferences();
        IsUnlocked = isUnlocked;
        IsEquipped = isEquipped;
        IsSelected = isSelected;

        if (checkkk != null)
        {
            checkkk.gameObject.SetActive(isEquipped);
        }

        if (locked != null)
        {
            locked.SetActive(!isUnlocked);
        }

        if (selectedVisual != null)
        {
            selectedVisual.SetActive(isSelected);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Clicked?.Invoke(this);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        SetPressedTint(true, tintInDuration);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        SetPressedTint(false, tintOutDuration);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        SetPressedTint(false, tintOutDuration);
    }

    void OnDisable()
    {
        SetPressedTint(false, 0f);
    }

    void SetPressedTint(bool isPressed, float duration)
    {
        Graphic[] graphics = GetComponentsInChildren<Graphic>(true);
        foreach (Graphic graphic in graphics)
        {
            if (graphic == null)
            {
                continue;
            }

            Color targetColor = isPressed
                ? MultiplyColor(graphic.color, pressedTint)
                : graphic.color;
            graphic.CrossFadeColor(targetColor, duration, true, true);
        }
    }

    static Color MultiplyColor(Color source, Color multiplier)
    {
        return new Color(
            source.r * multiplier.r,
            source.g * multiplier.g,
            source.b * multiplier.b,
            source.a * multiplier.a);
    }

    void CacheVisualReferences()
    {
        if (locked == null)
        {
            Transform lockTransform = transform.Find("Lock") ?? transform.Find("Locked");
            if (lockTransform != null)
            {
                locked = lockTransform.gameObject;
            }
        }

        if (locked != null)
        {
            Graphic[] lockGraphics = locked.GetComponentsInChildren<Graphic>(true);
            foreach (Graphic graphic in lockGraphics)
            {
                graphic.raycastTarget = false;
            }
        }

        if (checkkk == null)
        {
            Transform checkTransform = transform.Find("check") ?? transform.Find("Check");
            if (checkTransform != null)
            {
                checkkk = checkTransform.GetComponent<Image>();
            }
        }

        if (selectedVisual == null)
        {
            Transform focusTransform = transform.Find("Focus");
            if (focusTransform != null)
            {
                selectedVisual = focusTransform.gameObject;
            }
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        CacheVisualReferences();
        ApplyDefinition();
    }
#endif
}
