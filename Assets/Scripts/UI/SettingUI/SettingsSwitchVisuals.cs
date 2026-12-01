using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Components;

/// <summary>
/// Visual-only ON/OFF toggles for the settings rows (notification, screen shake).
/// Finds every child named Switch_On / Switch_Off, makes it tappable and flips fill, handle and label.
/// No setting is stored or applied yet.
/// </summary>
public sealed class SettingsSwitchVisuals : MonoBehaviour
{
    const string TableName = "ButtomUI";

    void Awake()
    {
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name != "Switch_On" && child.name != "Switch_Off") continue;
            if (child.GetComponent<SwitchToggle>() != null) continue;
            child.gameObject.AddComponent<SwitchToggle>().Setup(child.name == "Switch_On");
        }
    }

    sealed class SwitchToggle : MonoBehaviour, IPointerClickHandler
    {
        GameObject fill;
        RectTransform handle;
        TMP_Text label;
        LocalizeStringEvent labelEvent;
        float handleOffset;
        bool on;

        public void Setup(bool initialOn)
        {
            fill = transform.Find("Fill")?.gameObject;
            handle = transform.Find("Handle") as RectTransform;
            if (handle != null)
            {
                handleOffset = Mathf.Abs(handle.anchoredPosition.x);
                label = handle.GetComponentInChildren<TMP_Text>(true);
                labelEvent = handle.GetComponentInChildren<LocalizeStringEvent>(true);
            }
            Apply(initialOn);
        }

        public void OnPointerClick(PointerEventData eventData) => Apply(!on);

        void Apply(bool value)
        {
            on = value;
            if (fill != null) fill.SetActive(on);
            if (handle != null)
                handle.anchoredPosition = new Vector2(on ? handleOffset : -handleOffset, handle.anchoredPosition.y);
            if (labelEvent != null)
                labelEvent.StringReference.SetReference(TableName, on ? "common.on" : "common.off");
            else if (label != null)
                label.text = on ? "ON" : "OFF";
        }
    }
}
