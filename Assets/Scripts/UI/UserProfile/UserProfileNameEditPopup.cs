using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime popup used to edit and persist the current player's display name.
/// Keeping it runtime-created lets the existing profile layout stay unchanged.
/// </summary>
public sealed class UserProfileNameEditPopup : MonoBehaviour
{
    const float PanelWidth = 720f;
    const float PanelHeight = 400f;

    UserProfileManager userProfileManager;
    TMP_InputField nameInput;
    TMP_Text validationText;
    Action onClosed;

    public static UserProfileNameEditPopup Show(
        Transform parent,
        UserProfileManager userProfileManager,
        TMP_FontAsset font,
        Action onClosed)
    {
        GameObject popupObject = new("NameEditPopup", typeof(RectTransform), typeof(Image), typeof(UserProfileNameEditPopup));
        popupObject.transform.SetParent(parent, false);

        RectTransform popupRect = popupObject.GetComponent<RectTransform>();
        StretchToParent(popupRect);

        Image dimmedBackground = popupObject.GetComponent<Image>();
        dimmedBackground.color = new Color(0f, 0f, 0f, 0.65f);

        UserProfileNameEditPopup popup = popupObject.GetComponent<UserProfileNameEditPopup>();
        popup.userProfileManager = userProfileManager;
        popup.onClosed = onClosed;
        popup.Build(font);
        return popup;
    }

    void Build(TMP_FontAsset font)
    {
        Image panel = CreateImage("Panel", transform, new Color(0.08f, 0.24f, 0.5f, 1f));
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        panelRect.anchoredPosition = Vector2.zero;

        TMP_Text title = CreateText("Title", panel.transform, font, 46, TextAlignmentOptions.Center, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(PanelWidth - 80f, 70f));
        title.text = "Change Name";

        Image inputBackground = CreateImage("NameInputBackground", panel.transform, Color.white);
        SetRect(inputBackground.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 25f), new Vector2(PanelWidth - 100f, 80f));

        nameInput = inputBackground.gameObject.AddComponent<TMP_InputField>();
        nameInput.lineType = TMP_InputField.LineType.SingleLine;
        nameInput.contentType = TMP_InputField.ContentType.Standard;
        nameInput.text = userProfileManager != null ? userProfileManager.UserName : string.Empty;

        TMP_Text inputText = CreateText("Text", inputBackground.transform, font, 34, TextAlignmentOptions.Left, new Color(0.08f, 0.12f, 0.2f));
        SetRect(inputText.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-36f, -14f));
        inputText.textWrappingMode = TextWrappingModes.NoWrap;
        inputText.overflowMode = TextOverflowModes.Ellipsis;

        TMP_Text placeholder = CreateText("Placeholder", inputBackground.transform, font, 34, TextAlignmentOptions.Left, new Color(0.08f, 0.12f, 0.2f, 0.45f));
        SetRect(placeholder.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-36f, -14f));
        placeholder.text = "Enter your name";
        placeholder.textWrappingMode = TextWrappingModes.NoWrap;

        nameInput.textViewport = inputBackground.rectTransform;
        nameInput.textComponent = inputText;
        nameInput.placeholder = placeholder;
        nameInput.onSubmit.AddListener(_ => SaveName());

        validationText = CreateText("Validation", panel.transform, font, 24, TextAlignmentOptions.Center, new Color(1f, 0.78f, 0.78f));
        SetRect(validationText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -50f), new Vector2(PanelWidth - 100f, 44f));

        Button cancelButton = CreateButton("CancelButton", panel.transform, font, "Cancel", new Color(0.34f, 0.38f, 0.52f));
        SetRect(cancelButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(-25f, 30f), new Vector2(250f, 80f));
        cancelButton.onClick.AddListener(Close);

        Button saveButton = CreateButton("SaveButton", panel.transform, font, "Save", new Color(0.1f, 0.65f, 0.95f));
        SetRect(saveButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(25f, 30f), new Vector2(250f, 80f));
        saveButton.onClick.AddListener(SaveName);

        StartCoroutine(SelectInputOnNextFrame());
    }

    void SaveName()
    {
        string nextName = nameInput != null ? nameInput.text.Trim() : string.Empty;
        if (string.IsNullOrEmpty(nextName))
        {
            validationText.text = "Please enter a name.";
            nameInput?.ActivateInputField();
            return;
        }

        userProfileManager?.SetUserName(nextName);
        Close();
    }

    void Close()
    {
        onClosed?.Invoke();
    }

    IEnumerator SelectInputOnNextFrame()
    {
        yield return null;
        if (nameInput == null)
        {
            yield break;
        }

        nameInput.Select();
        nameInput.ActivateInputField();
    }

    static Image CreateImage(string name, Transform parent, Color color)
    {
        GameObject imageObject = new(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.GetComponent<Image>();
        image.color = color;
        return image;
    }

    static TMP_Text CreateText(string name, Transform parent, TMP_FontAsset font, float fontSize, TextAlignmentOptions alignment, Color color)
    {
        GameObject textObject = new(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = font != null ? font : TMP_Settings.defaultFontAsset;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        return text;
    }

    static Button CreateButton(string name, Transform parent, TMP_FontAsset font, string label, Color color)
    {
        Image buttonImage = CreateImage(name, parent, color);
        Button button = buttonImage.gameObject.AddComponent<Button>();
        TMP_Text buttonText = CreateText("Text", button.transform, font, 32, TextAlignmentOptions.Center, Color.white);
        StretchToParent(buttonText.rectTransform);
        buttonText.text = label;
        return button;
    }

    static void StretchToParent(RectTransform rectTransform)
    {
        SetRect(rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
    }

    static void SetRect(RectTransform rectTransform, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        rectTransform.anchorMin = anchorMin;
        rectTransform.anchorMax = anchorMax;
        rectTransform.pivot = pivot;
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = sizeDelta;
    }
}
