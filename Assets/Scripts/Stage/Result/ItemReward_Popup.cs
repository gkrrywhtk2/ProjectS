using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;

public class ItemReward_Popup : MonoBehaviour
{
    public TMP_Text itemName;
    public ItemFrameData itemframedata;
    public TMP_Text itemDesc;

    RewardItemData currentItem;

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        Refresh();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    public void Open(RewardItemData item)
    {
        bool newlyOpened = !gameObject.activeSelf;
        currentItem = item;
        gameObject.SetActive(true);
        Refresh();
        if (newlyOpened && item != null) UiAudioFeedback.Input(ProjectS.Audio.SoundId.UiPopupOpen);
    }

    public void Close()
    {
        if (gameObject.activeSelf) UiAudioFeedback.Input(ProjectS.Audio.SoundId.UiPopupClose);
        gameObject.SetActive(false);
    }

    public void Refresh()
    {
        if (currentItem == null)
        {
            return;
        }

        if (itemName != null)
        {
            itemName.text = currentItem.ItemName;
        }

        if (itemDesc != null)
        {
            itemDesc.text = currentItem.Description;
        }

        if (itemframedata == null)
        {
            return;
        }

        itemframedata.gameObject.SetActive(true);
        itemframedata.BindIconOnly(currentItem);
    }

    void HandleLocaleChanged(UnityEngine.Localization.Locale locale)
    {
        Refresh();
    }
}
