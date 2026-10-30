using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class TostMessages : MonoBehaviour
{
    const string ToastTable = "ToastMessage";
    const string ComingSoonKey = "toast.coming_soon";
    const string NotEnoughCurrencyKey = "toast.not_enough_currency";
    const string NotEnoughEnergyKey = "toast.not_enough_energy";
    const string NotEnoughDungeonKeyKey = "toast.not_enough_dungeon_key";
    const string SameNameKey = "toast.same_name";
    const string StageLockedKey = "toast.stage_locked";
    const string DailyDungeonStageLockedKey = "toast.daily_dungeon_stage_locked";
    const string RuneEquipSlotFullKey = "toast.rune_equip_slot_full";
    const string DailyLoginClaimFailedKey = "toast.daily_login_claim_failed";
    const string HeroNotOwnedKey = "toast.hero_not_owned";
    const string PlayerLevelLockedKey = "toast.player_level_locked";

    public ToastMessage parent;
    public Sprite[] colors;
    public TMP_Text message;

    Image backgroundImage;
    LocalizedFontManager localizedFontManager;
    ToastMessageMenu currentMenu = ToastMessageMenu.ComingSoon;
    ToastMessageColorType currentColorType = ToastMessageColorType.Blue;
    Color defaultMessageColor = Color.white;
    bool hasDefaultMessageColor;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        Refresh(currentMenu);
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
    }

    void OnValidate()
    {
        CacheReferences();
    }

    public void Refresh(ToastMessageMenu menu)
    {
        Refresh(menu, currentColorType);
    }

    public void Refresh(ToastMessageMenu menu, ToastMessageColorType colorType)
    {
        currentMenu = menu;
        currentColorType = colorType;
        CacheReferences();
        RefreshColor(colorType);
        RefreshMessage(menu);
    }

    public void ColseParent()
    {
        if (parent != null)
        {
            parent.gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(false);
    }

    public void CloseParent()
    {
        ColseParent();
    }

    void RefreshColor(ToastMessageColorType colorType)
    {
        if (backgroundImage == null || colors == null || colors.Length == 0)
        {
            return;
        }

        int colorIndex = Mathf.Clamp((int)colorType, 0, colors.Length - 1);
        Sprite color = colors[colorIndex];
        if (color != null)
        {
            backgroundImage.sprite = color;
        }
    }

    void RefreshMessage(ToastMessageMenu menu)
    {
        if (message == null)
        {
            return;
        }

        string localizedMessage = LocalizationSettings.StringDatabase.GetLocalizedString(ToastTable, GetMessageKey(menu));
        if (menu == ToastMessageMenu.StageLocked)
        {
            ToastMessage toastParent = parent != null ? parent : ToastMessage.Instance;
            int requiredStageNumber = toastParent != null ? toastParent.StageLockedRequiredStageNumber : 1;
            int requiredStageLevel = toastParent != null ? toastParent.StageLockedRequiredStageLevel : 1;
            message.text = string.Format(localizedMessage, requiredStageNumber, requiredStageLevel);
        }
        else if (menu == ToastMessageMenu.DailyDungeonStageLocked)
        {
            ToastMessage toastParent = parent != null ? parent : ToastMessage.Instance;
            int requiredLevel = toastParent != null ? toastParent.DailyDungeonStageLockedRequiredLevel : 1;
            message.text = string.Format(localizedMessage, requiredLevel);
        }
        else if (menu == ToastMessageMenu.PlayerLevelLocked)
        {
            ToastMessage toastParent = parent != null ? parent : ToastMessage.Instance;
            int requiredLevel = toastParent != null ? toastParent.PlayerLevelLockedRequiredLevel : 1;
            message.text = string.Format(localizedMessage, requiredLevel);
        }
        else
        {
            message.text = localizedMessage;
        }

        message.color = defaultMessageColor;
        UiTextStyle.SetRole(message, UiTextRole.Body);
        localizedFontManager?.ApplyFonts(transform);
    }

    static string GetMessageKey(ToastMessageMenu menu)
    {
        return menu switch
        {
            ToastMessageMenu.AdInDevelopment => "toast.ad_in_development",
            ToastMessageMenu.EnergyPurchaseLimit => "toast.energy_purchase_limit",
            ToastMessageMenu.EnergyPurchaseSaveFailed => "toast.energy_purchase_save_failed",
            ToastMessageMenu.EnergyPurchaseUnavailable => "toast.energy_purchase_unavailable",
            ToastMessageMenu.NotEnoughCurrency => NotEnoughCurrencyKey,
            ToastMessageMenu.NotEnoughEnergy => NotEnoughEnergyKey,
            ToastMessageMenu.NotEnoughDungeonKey => NotEnoughDungeonKeyKey,
            ToastMessageMenu.SameName => SameNameKey,
            ToastMessageMenu.StageLocked => StageLockedKey,
            ToastMessageMenu.DailyDungeonStageLocked => DailyDungeonStageLockedKey,
            ToastMessageMenu.RuneEquipSlotFull => RuneEquipSlotFullKey,
            ToastMessageMenu.DailyLoginClaimFailed => DailyLoginClaimFailedKey,
            ToastMessageMenu.HeroNotOwned => HeroNotOwnedKey,
            ToastMessageMenu.PlayerLevelLocked => PlayerLevelLockedKey,
            _ => ComingSoonKey
        };
    }

    void OnSelectedLocaleChanged(Locale locale)
    {
        Refresh(currentMenu);
    }

    void CacheReferences()
    {
        if (backgroundImage == null)
        {
            backgroundImage = GetComponent<Image>();
        }

        if (parent == null)
        {
            parent = GetComponentInParent<ToastMessage>(true);
        }

        if (message == null)
        {
            message = GetComponentInChildren<TMP_Text>(true);
        }

        if (message != null && !hasDefaultMessageColor)
        {
            defaultMessageColor = message.color;
            hasDefaultMessageColor = true;
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = GetComponentInParent<LocalizedFontManager>();
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
        }
    }
}
