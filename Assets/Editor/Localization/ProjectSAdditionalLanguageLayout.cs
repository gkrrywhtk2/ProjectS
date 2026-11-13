using System;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>Screen-specific calibration candidates for the additional language pilot.</summary>
internal static class ProjectSAdditionalLanguageLayout
{
    static void Edit(GameObject root, string path, string locale, Action<UiTextStyle.LocaleOverride> edit)
    {
        var item = root.transform.Find(path);
        var style = item != null ? item.GetComponent<UiTextStyle>() : null;
        if (style == null) throw new InvalidOperationException("Missing pilot text style: " + root.name + "/" + path);
        edit(style.EditLocale(locale));
    }

    static void Point(GameObject root, string path, string locale, float size, bool multiline = false)
        => Edit(root, path, locale, c => { c.pointSize = size; c.multiline = multiline; c.maximumLines = multiline ? 2 : 0; });

    public static void ApplyPilot(GameObject root, string screen, string locale)
    {
        bool additional = locale is "fr" or "de" or "ru" or "es-419" or "th" or "vi";
        if (screen == "Home_Basic" && additional)
        {
            foreach (string name in new[] { "Button_DailyBonus", "Button_DailyQuest" })
                Edit(root, "Group_LeftMenu/" + name + "/Text_News", locale, c => {
                    // This compact action is already about 19 units in the
                    // approved English/Japanese views. Preserve that one-line
                    // treatment instead of putting text over the icon.
                    c.pointSize = locale == "vi" ? (name == "Button_DailyBonus" ? 16.5f : 17.5f) : 19;
                    c.size = new Vector2(122, 46);
                    c.multiline = false; c.maximumLines = 1;
                });
        }
        if (screen == "Hero_HomeAndRune" && additional)
        {
            foreach (var card in root.GetComponentsInChildren<HeroHome_HeroCard>(true))
            {
                var text = new SerializedObject(card).FindProperty("sliderText").objectReferenceValue as TMP_Text;
                if (text == null || !text.TryGetComponent(out UiTextStyle style))
                    throw new InvalidOperationException("Missing hero card progress text style.");
                var calibration = style.EditLocale(locale);
                calibration.size = new Vector2(174, 0);
                calibration.positionOffset = new Vector2(8, 0);
                // Keep the longest progress value inside the bar and clear of
                // the level badge. The new fonts have different digit widths.
                calibration.pointSize = locale switch
                {
                    "ru" or "vi" => 20,
                    "th" => 19,
                    _ => 19.5f
                };
            }
            // These are the four fixed-width navigation cells owned by this
            // screen. Calibrate only the labels whose measured glyphs cross a
            // neighbour or their cell; retain the profile minimum of 26.
            void Menu(string item, float size, float offset = 0)
                => Edit(root, "BottomMenu/" + item + "/Text_" + item, locale, c => {
                    c.pointSize = size;
                    c.positionOffset = new Vector2(offset, 0);
                });
            switch (locale)
            {
                case "fr": Menu("Inventory", 26.5f); break;
                case "es-419": Menu("Inventory", 26); break;
                case "th": Menu("Mastery", 26); break;
                case "vi": Menu("Shop", 26); Menu("Heroes", 26); Menu("Mastery", 26); break;
            }
        }
        if (screen == "Popup_Mailbox_List" && locale is "de" or "ru" or "es-419")
        {
            Edit(root, "Popup07_Topbar_Divided_Scroll/Button_Delete/Text (TMP)", locale, c => {
                c.pointSize = 40; c.size = new Vector2(350, 116); c.multiline = true; c.maximumLines = 2;
            });
        }
        if (screen == "Popup_ShopBoxDropInfo" && locale is "fr" or "de" or "ru" or "es-419")
        {
            foreach (var row in root.GetComponentsInChildren<ShopBoxDropInfoRow>(true))
            {
                var c = row.itemName.GetComponent<UiTextStyle>().EditLocale(locale);
                c.size = new Vector2(414, 100); c.positionOffset = Vector2.zero;
                c.multiline = true; c.maximumLines = 2;
            }
        }
        if (screen.StartsWith("skill-actual-", StringComparison.Ordinal)
            && locale is "fr" or "de" or "ru" or "es-419" or "th" or "vi")
        {
            if (locale is "fr" or "de" or "ru" or "es-419")
            {
                var owner = root.GetComponentInChildren<SkillInfo>(true);
                var title = owner != null && owner.skill_Name != null ? owner.skill_Name.GetComponent<UiTextStyle>() : null;
                if (title == null) throw new InvalidOperationException("Missing skill title typography.");
                var titleCalibration = title.EditLocale(locale);
                titleCalibration.size = new Vector2(720, 0);
                titleCalibration.multiline = false; titleCalibration.maximumLines = 1;
            }
            // SkillStat owns these explicit label/value references. Give the
            // name more of the card while retaining a separate numeric column.
            foreach (var stat in root.GetComponentsInChildren<SkillStat>(true))
            {
                var nameStyle = stat.statName.GetComponent<UiTextStyle>();
                var title = nameStyle.EditLocale(locale);
                title.overrideColumn = true; title.column = new Vector2(0, .60f);
                title.multiline = true; title.maximumLines = 2;
                foreach (var text in new[] { stat.statValue, stat.statValue_Next })
                {
                    if (text == null) continue;
                    var value = text.GetComponent<UiTextStyle>().EditLocale(locale);
                    value.overrideColumn = true; value.column = new Vector2(.60f, 1);
                }
            }
        }
        if (screen == "Settings")
        {
            const string basePath = "Popup08_Topbar_Divided/";
            if (locale is "fr" or "de" or "es-419")
                Edit(root, basePath + "Middle/Group_List/Screenshake/Text (TMP)", locale, c => {
                    c.size = new Vector2(360, 64); c.positionOffset = new Vector2(72.83f, 0);
                });
            void Button(string name, float size, bool wrap = false)
                => Edit(root, basePath + "Button_" + name + "/Text (TMP)", locale, c => {
                    c.pointSize = size; c.multiline = wrap; c.maximumLines = wrap ? 2 : 0; c.size = new Vector2(350, 0);
                });
            switch (locale)
            {
                case "fr": Button("Help", 40, true); Button("TermsOfService", 40, true); break;
                case "de": Button("Help", 40, true); Button("TermsOfService", 40, true); Button("DeleteAccount", 40, true); break;
                case "ru": Button("Help", 40, true); Button("Privacy", 40, true); Button("TermsOfService", 40, true); Button("DeleteAccount", 40, true); break;
                case "es-419": Button("TermsOfService", 40, true); Button("DeleteAccount", 40, true); break;
                case "th": Button("TermsOfService", 42); break;
                case "vi": Button("Help", 40, true); Button("TermsOfService", 40, true); break;
            }
        }
        if (screen == "PauseSafeArea")
        {
            if (locale == "th")
                Edit(root, "PauseLayoutRoot/TopLayout/Title/Text_Title", locale, c => {
                    // Thai tone marks need more vertical room inside the title ribbon.
                    c.pointSize = 58;
                    c.size = new Vector2(0, 110);
                    c.positionOffset = new Vector2(0, -5);
                });
            float width = locale switch { "fr" => 450, "de" => 480, "ru" => 400, "vi" => 510, _ => 0 };
            if (width > 0)
            {
                const string divider = "PauseLayoutRoot/MiddleLayout/Title_LIne02_Divider/";
                var title = root.transform.Find(divider + "Text_Title").GetComponent<UiTextStyle>();
                Edit(root, divider + "Text_Title", locale, c => {
                    title.ConfigureDivider((RectTransform)root.transform.Find(divider + "TitleLine_Left"),
                        (RectTransform)root.transform.Find(divider + "TitleLine_Right"));
                    c.size = new Vector2(width, 0); c.dividerTextWidth = width;
                });
            }
        }
        if (screen == "Play_Result" && locale is "fr" or "de" or "es-419" or "vi")
        {
            const string titlePath = "Title_Line01/";
            var title = root.transform.Find(titlePath + "Text_Title").GetComponent<UiTextStyle>();
            Edit(root, titlePath + "Text_Title", locale, c => {
                title.ConfigureDivider((RectTransform)root.transform.Find(titlePath + "TitleLine_Left"),
                    (RectTransform)root.transform.Find(titlePath + "TitleLine_Right"));
                c.size = new Vector2(430, 0); c.dividerTextWidth = 430;
                c.multiline = false; c.maximumLines = 1;
            });
        }
        if (screen == "TOP_Slider" && locale is "de" or "es-419" or "vi")
            Edit(root, "Text_StageName", locale, c => {
                // The stage owner appends its level to the localized name. Keep
                // the name on the title row and clear of the progress bar.
                c.size = new Vector2(650, 0); c.pointSize = locale is "es-419" or "vi" ? 40 : 0;
                c.multiline = false; c.maximumLines = 1;
            });
        if (screen == "Shop")
        {
            float size = locale switch { "fr" => 31, "de" => 31, "es-419" => 31, "ru" => 26, "vi" => 30, _ => 0 };
            if (size > 0)
                foreach (string box in new[] { "NormalBox", "EpicBox" })
                    Point(root, "Scroll View/Viewport/Content/Box/Group_CardFrame03 (1)/" + box
                        + "/Group_Price/Button01_85_BtnIconText_Blue/Group_IconText/Text", locale, size);
        }
        if (screen == "ContentsPage" || screen == "AbilityPage")
        {
            if (locale is "fr" or "de" or "es-419")
                Edit(root, screen == "ContentsPage" ? "Bottom/MenuBar (1)/Skill_b/Text" : "Bottom/MenuBar/Skill_b/Text", locale, c => {
                    c.pointSize = 40; c.size = new Vector2(195, 100);
                    c.multiline = locale != "es-419"; c.maximumLines = c.multiline ? 2 : 0;
                });
            if (screen == "ContentsPage" && locale == "de")
                foreach (string card in new[] { "ContentList_Gold", "ContentList_Gold (1)" })
                    Point(root, "Bottom/Scroll View_Skill/Viewport/Content/" + card + "/Button01_85_BtnText_Blue/Text", locale, 31);
        }
    }

}
