using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Object = UnityEngine.Object;

/// <summary>Isolated UI pilot using actual String Tables and the existing capture path.</summary>
public static class ProjectSAdditionalLanguageCapture
{
    const string Output = "Logs/AdditionalLanguages/pilot-captures";
    static readonly string[] NewCodes = { "fr", "de", "ru", "es-419", "th", "vi" };
    [Serializable] sealed class Report { public string unityVersion; public List<ProjectSKoreanTypographyValidation.Frame> frames = new(); public List<string> failures = new(); }

    // Preview rendering must not append sample glyphs to the project's existing
    // dynamic atlases. A missing prewarmed glyph remains visible as a QA failure.
    internal static List<(TMP_FontAsset font, AtlasPopulationMode mode)> FreezeFontPopulation()
    {
        var fonts = new HashSet<TMP_FontAsset>();
        var queue = new Queue<TMP_FontAsset>(UiTypographyTheme.Current.localeProfiles
            .Where(p => p != null).SelectMany(p => p.Fonts).Where(f => f != null));
        // Canvas.ForceUpdateCanvases also touches other open editor canvases. Their
        // authored fonts are not necessarily in the current typography profiles.
        // This inventory runs once per editor capture/test, never in the player loop.
        foreach (var loaded in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (loaded != null) queue.Enqueue(loaded);
        if (TMP_Settings.defaultFontAsset != null) queue.Enqueue(TMP_Settings.defaultFontAsset);
        foreach (var fallback in TMP_Settings.fallbackFontAssets ?? new List<TMP_FontAsset>())
            if (fallback != null) queue.Enqueue(fallback);
        while (queue.Count > 0)
        {
            var font = queue.Dequeue();
            if (font == null || !fonts.Add(font)) continue;
            foreach (var fallback in font.fallbackFontAssetTable ?? new List<TMP_FontAsset>())
                if (fallback != null) queue.Enqueue(fallback);
        }
        var modes = fonts.Select(font => (font, font.atlasPopulationMode)).ToList();
        foreach (var pair in modes) pair.font.atlasPopulationMode = AtlasPopulationMode.Static;
        return modes;
    }

    [MenuItem("Tools/ProjectS/Localization/Capture Additional Language Pilot")]
    public static void Capture() => CaptureInternal(true, Output);

    public static void CaptureApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/applied-captures");
    public static void CaptureReviewedPausePilot() => CaptureInternal(true, "Logs/AdditionalLanguages/pause-title-pilot", false, true,
        new[] { "PauseSafeArea" }, true);
    public static void CaptureReviewedPauseApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/pause-title-applied", false, true,
        new[] { "PauseSafeArea" }, true);
    public static void CaptureReviewedSkillPilot() => CaptureInternal(true, "Logs/AdditionalLanguages/skill-title-pilot", false, true,
        new[] { "skill-actual-4", "skill-actual-6", "skill-actual-8", "skill-actual-10" }, true);
    public static void CaptureReviewedSkillApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/skill-title-applied", false, true,
        new[] { "skill-actual-4", "skill-actual-6", "skill-actual-8", "skill-actual-10" }, true);
    public static void CaptureLockedSkills() => CaptureInternal(false, "Logs/AdditionalLanguages/skill-locked", false, true,
        new[] { "skill-locked-7", "skill-locked-8", "skill-locked-max-8" }, true);
    public static void CaptureSkills() => CaptureInternal(false, "Logs/AdditionalLanguages/skill-captures", true);
    public static void CaptureExpanded() => CaptureInternal(true, "Logs/AdditionalLanguages/expanded-captures", false, true);
    public static void CaptureExpandedApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/expanded-applied-final", false, true);
    public static void CaptureExpandedCompact() => CaptureInternal(false, "Logs/AdditionalLanguages/expanded-compact-final", false, true, height: 2080);
    public static void CaptureCoreCompact() => CaptureInternal(false, "Logs/AdditionalLanguages/core-compact-final", false, true,
        new[] { "Settings", "SettingsLanguage", "PauseSafeArea", "Shop", "ContentsPage" }, true, height: 2080);
    public static void CaptureLanguageFlags()
    {
        CaptureInternal(false, "Logs/LanguageFlags-2026-11-14/portrait", false, false,
            new[] { "SettingsLanguage" }, true, height: 2532);
        CaptureInternal(false, "Logs/LanguageFlags-2026-11-14/compact", false, false,
            new[] { "SettingsLanguage" }, true, height: 2080);
    }
    public static void CaptureFocused() => CaptureInternal(true, "Logs/AdditionalLanguages/focused-captures", false, true,
        new[] { "Home_Basic", "Popup_Mailbox_List", "Popup_ShopBoxDropInfo", "Play_Result" }, true);
    public static void CaptureFocusedApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/focused-applied-captures", false, true,
        new[] { "Home_Basic", "Popup_Mailbox_List", "Popup_ShopBoxDropInfo", "Play_Result" }, true);
    public static void CaptureDropDetail() => CaptureInternal(true, "Logs/AdditionalLanguages/drop-detail-captures", false, true,
        new[] { "Popup_ShopBoxDropInfo" }, false, true);
    public static void CaptureDropDetailApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/drop-detail-applied-captures", false, true,
        new[] { "Popup_ShopBoxDropInfo" }, false, true);
    public static void CaptureMonsterPopups() => CaptureInternal(false, "Logs/AdditionalLanguages/monster-captures", false, false,
        new[] { "monster-actual-5", "monster-actual-6", "monster-actual-9" }, true);
    public static void CaptureHeroCardsPilot() => CaptureInternal(true, "Logs/AdditionalLanguages/hero-cards-pilot", false, true,
        new[] { "Hero_HomeAndRune" }, true);
    public static void CaptureHeroCardsApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/hero-cards-applied", false, true,
        new[] { "Hero_HomeAndRune" }, true);
    public static void CaptureRewardAndFusion() => CaptureInternal(false, "Logs/AdditionalLanguages/reward-and-fusion", false, true,
        new[] { "Daily_Bonus_7Day", "Inventory_Fusion" }, true);
    public static void CaptureAbilityPilot() => CaptureInternal(true, "Logs/AdditionalLanguages/ability-menu-pilot", false, true,
        new[] { "AbilityPage" }, true);
    public static void CaptureAbilityApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/ability-menu-applied", false, true,
        new[] { "AbilityPage" }, true);
    public static void CaptureResultFinalPilot() => CaptureInternal(true, "Logs/AdditionalLanguages/result-final-pilot", false, true,
        new[] { "Play_Result" }, true, sampleResultFinal: true);
    public static void CaptureResultFinalApplied() => CaptureInternal(false, "Logs/AdditionalLanguages/result-final-applied", false, true,
        new[] { "Play_Result" }, true, sampleResultFinal: true);
    public static void CaptureActualStageHud()
    {
        for (int stage = 1; stage <= 4; stage++)
            CaptureInternal(false, "Logs/AdditionalLanguages/hud-stage-" + stage, false, true,
                new[] { "TOP_Slider" }, true, hudStage: stage);
    }
    public static void CaptureActualStageHudPilot()
    {
        for (int stage = 1; stage <= 4; stage++)
            CaptureInternal(true, "Logs/AdditionalLanguages/hud-pilot-" + stage, false, true,
                new[] { "TOP_Slider" }, true, hudStage: stage);
    }
    public static void CaptureActualStageHudApplied()
    {
        for (int stage = 1; stage <= 4; stage++)
            CaptureInternal(false, "Logs/AdditionalLanguages/hud-applied-" + stage, false, true,
                new[] { "TOP_Slider" }, true, hudStage: stage);
    }

    static void CaptureInternal(bool pilot, string output, bool skillsOnly = false, bool expanded = false,
        string[] selectedScreens = null, bool includeExisting = false, bool scrollShop = false, int height = 2532,
        bool sampleResultFinal = false, int hudStage = 0)
    {
        var actual = ProjectSLanguageCatalog.Load();
        var fixture = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(actual), fixture);
        var serialized = new SerializedObject(fixture); var rows = serialized.FindProperty("languages");
        for (int i = 0; i < rows.arraySize; i++)
        {
            var item = rows.GetArrayElementAtIndex(i);
            if (NewCodes.Contains(item.FindPropertyRelative("code").stringValue)) item.FindPropertyRelative("state").enumValueIndex = 1;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var cache = typeof(ProjectSLanguageCatalog).GetField("cached", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = LocalizationSettings.SelectedLocale;
        var fontModes = FreezeFontPopulation();
        var lights = Resources.FindObjectsOfTypeAll<Light2D>().Where(l => l != null && l.gameObject.scene.IsValid() && l.isActiveAndEnabled).ToArray();
        foreach (var light in lights) light.enabled = false;
        UnityEngine.SceneManagement.Scene scene = default;
        Directory.CreateDirectory(output);
        var report = new Report { unityVersion = Application.unityVersion };
        try
        {
            cache.SetValue(null, fixture);
            scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            var settings = all.Select(t => t.GetComponent<SettingUI>()).First(s => s != null && s.selectedLanguageLabel != null);
            var accountReset = all.Select(t => t.GetComponent<PlayerAccountResetUI>()).Single(c => c != null);
            var monsterPopup = all.Select(t => t.GetComponent<MonsterPopupUI>()).Single(c => c != null);
            var skills = all.First(t => ProjectSKoreanTypographyValidation.PathOf(t) == "UIRoot/Canvas/AbilityPage/SkillInfoUI");
            var names = selectedScreens ?? (expanded ? new[] { "Home_Basic", "Play_Result", "Hero_HomeAndRune", "Popup_Mailbox_List",
                "TOP_Slider", "BossStageEntry", "Daily_Bonus_7Day", "Mission_List", "Popup_EnergyPurchase",
                "Popup_ShopBoxDropInfo", "AbilityPage", "Hero_Detail", "Inventory_Fusion", "Equipment",
                "World_Dungeon_List", "Stages", "BossRanking", "Reward_Open", "Reward_NormalBox",
                "Reward_Chest_Special", "SellUI", "GlobalStat_PopUp", "Popup_Toast", "Character_Skill" }
                : skillsOnly ? Enumerable.Range(0, 11).Select(i => "skill-actual-" + i).ToArray()
                : new[] { "Settings", "SettingsLanguage", "PauseSafeArea", "Shop", "DataResetConfirmUI", "ContentsPage", "skill-actual-0" });
            var codes = expanded && !includeExisting ? NewCodes : NewCodes.Concat(new[] { "ko", "en", "ja", "pt-PT", "pt-BR" });
            foreach (string code in codes)
            {
                foreach (string name in names)
                {
                    try
                    {
                        var source = name is "Settings" or "SettingsLanguage" ? settings.gameObject : name.StartsWith("skill-actual-", StringComparison.Ordinal) || name.StartsWith("skill-locked-", StringComparison.Ordinal) ? skills.gameObject
                            : name.StartsWith("monster-actual-", StringComparison.Ordinal) ? monsterPopup.gameObject
                            : (all.FirstOrDefault(t => ProjectSKoreanTypographyValidation.PathOf(t) == "UIRoot/Canvas/" + name)
                                ?? all.FirstOrDefault(t => t.name == name))?.gameObject;
                        if (source == null) { report.failures.Add(code + "/" + name + ": source not found"); continue; }
                        Action<GameObject> bind = copy => {
                            if (name is "Settings" or "SettingsLanguage")
                            {
                                var view = copy.GetComponent<SettingUI>(); view.EnsureLanguageRows();
                                view.RefreshLanguage(LocalizationSettings.SelectedLocale);
                                if (name == "SettingsLanguage")
                                {
                                    copy.transform.Find("Popup08_Topbar_Divided").gameObject.SetActive(false);
                                    copy.transform.Find("Language").gameObject.SetActive(true);
                                }
                            }
                            if (name == "DataResetConfirmUI") BindAccountReset(copy, accountReset);
                            if (name == "Shop")
                            {
                                // The countdown is owned by ShopManager rather
                                // than by a LocalizeStringEvent on the label.
                                var timer = copy.transform.Find("Scroll View/Viewport/Content/DailyDeals (1)/BorderFrame_Oval46_Timer/Text (TMP)")
                                    ?.GetComponent<TMP_Text>();
                                if (timer == null) throw new InvalidOperationException("Missing shop countdown label.");
                                var holder = new GameObject("Shop countdown owner"); holder.SetActive(false);
                                holder.transform.SetParent(copy.transform, false);
                                var owner = holder.AddComponent<ShopManager>(); owner.time = timer;
                                typeof(ShopManager).GetMethod("RefreshDailyDealsResetTime", BindingFlags.Instance | BindingFlags.NonPublic)
                                    .Invoke(owner, null);
                                if (string.IsNullOrWhiteSpace(timer.text)) throw new InvalidOperationException("The shop countdown did not bind.");
                            }
                            if (name.StartsWith("monster-actual-", StringComparison.Ordinal))
                            {
                                string id = name.Substring("monster-actual-".Length);
                                var data = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/MonsterData_" + id + ".asset");
                                if (data == null) throw new InvalidOperationException("Missing monster data: " + id);
                                copy.GetComponent<MonsterPopupUI>().Open(data);
                            }
                            if (name.StartsWith("skill-locked-", StringComparison.Ordinal))
                            {
                                int id = int.Parse(name.Substring(name.LastIndexOf('-') + 1));
                                var definition = AssetDatabase.FindAssets("t:SkillDefinitionSO")
                                    .Select(g => AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(AssetDatabase.GUIDToAssetPath(g)))
                                    .First(s => s.SkillId == id);
                                var view = copy.GetComponentInChildren<SkillInfo>(true);
                                view.gameObject.SetActive(true);
                                view.Refresh(new SkillFrameViewData(definition,
                                    new SkillProgressData { isOwned = false, level = 0,
                                        exp = name.StartsWith("skill-locked-max-", StringComparison.Ordinal) ? int.MaxValue : 0 }, null, 300, 3000, 100));
                            }
                            if (pilot) ProjectSAdditionalLanguageLayout.ApplyPilot(copy, name, code);
                            if (sampleResultFinal && name == "Play_Result")
                            {
                                var owner = copy.GetComponent<ResultManager>();
                                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/Prefabs/Prefabs_DemoScene_Panels/Icon_Anim.anim");
                                if (owner == null || owner.resultIconAnim == null || clip == null)
                                    throw new InvalidOperationException("Missing result animation reference.");
                                clip.SampleAnimation(owner.resultIconAnim.gameObject, clip.length);
                            }
                            if (name == "TOP_Slider")
                            {
                                int stage = hudStage > 0 ? hudStage : 1;
                                var profile = AssetDatabase.LoadAssetAtPath<StageSpawnProfile>(
                                    $"Assets/Scripts/Stage/StageProfile/Stage{stage}/StageSpawnProfile_Stage{stage}_Lv9.asset");
                                var hud = copy.GetComponent<InGameTopSlider>();
                                if (profile == null || hud == null) throw new InvalidOperationException("Missing stage HUD/profile " + stage);
                                hud.ApplyStage(null, profile);
                                string expected = LocalizationSettings.StringDatabase.GetLocalizedString(profile.StageName.TableKey, profile.StageName.Key)
                                    + " Lv" + profile.StageLevel;
                                if (hud.stage_Name.text != expected) throw new InvalidOperationException("Stage HUD did not use the selected String Table.");
                            }
                            if (scrollShop && name == "Popup_ShopBoxDropInfo")
                            {
                                Canvas.ForceUpdateCanvases();
                                copy.GetComponent<ShopBoxDropInfoPopup>().scrollRect.verticalNormalizedPosition = .65f;
                                Canvas.ForceUpdateCanvases();
                            }
                        };
                        report.frames.Add(ProjectSKoreanTypographyValidation.Render(source, name, code,
                            height < 2532 ? "additional-pilot-compact" : "additional-pilot", 1170, height,
                            bind: bind, imageDirectory: output,
                            afterRender: copy => {
                                if (name.StartsWith("skill-actual-", StringComparison.Ordinal) || name.StartsWith("skill-locked-", StringComparison.Ordinal)) AuditSkillRows(copy, name, code, report.failures);
                                if (name == "Popup_ShopBoxDropInfo") AuditDropRows(copy, code, report.failures);
                                if (name == "Hero_HomeAndRune")
                                {
                                    AuditHeroCards(copy, code, report.failures);
                                    AuditHeroMenu(copy, code, report.failures);
                                }
                            }));
                    }
                    catch (Exception error) { report.failures.Add(code + "/" + name + ": " + error); }
                }
            }
        }
        finally
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            cache.SetValue(null, actual); LocalizationSettings.SelectedLocale = previous;
            foreach (var light in lights) if (light != null) light.enabled = true;
            foreach (var (font, mode) in fontModes) if (font != null) font.atlasPopulationMode = mode;
            Object.DestroyImmediate(fixture);
            File.WriteAllText(output + "/report.json", JsonUtility.ToJson(report, true));
        }
    }

    static void AuditHeroMenu(GameObject copy, string locale, List<string> failures)
    {
        var menu = copy.transform.Find("BottomMenu") as RectTransform;
        if (menu == null) { failures.Add(locale + "/hero menu: missing owner"); return; }
        var labels = new List<(TMP_Text text, Bounds bounds)>();
        foreach (string item in new[] { "Shop", "Heroes", "Inventory", "Mastery" })
        {
            var text = menu.Find(item + "/Text_" + item)?.GetComponent<TMP_Text>();
            if (text == null || !text.gameObject.activeInHierarchy || !BoundsIn(text, menu, out var bounds)) continue;
            var parent = text.transform.parent as RectTransform;
            if (parent != null && BoundsIn(text, parent, out var local)
                && (local.min.x < parent.rect.xMin - 2 || local.max.x > parent.rect.xMax + 2))
                failures.Add(locale + "/hero menu: label exceeds its cell: " + text.text);
            foreach (var previous in labels)
                if (bounds.min.x < previous.bounds.max.x + 2 && bounds.max.x > previous.bounds.min.x - 2
                    && bounds.min.y < previous.bounds.max.y && bounds.max.y > previous.bounds.min.y)
                    failures.Add(locale + "/hero menu: labels overlap: " + previous.text.text + " / " + text.text);
            labels.Add((text, bounds));
        }
    }

    static void AuditHeroCards(GameObject copy, string locale, List<string> failures)
    {
        foreach (var card in copy.GetComponentsInChildren<HeroHome_HeroCard>(true))
        {
            if (!card.gameObject.activeInHierarchy) continue;
            var owner = new SerializedObject(card);
            var text = owner.FindProperty("sliderText").objectReferenceValue as TMP_Text;
            var badge = owner.FindProperty("badgeImage").objectReferenceValue as Image;
            var area = card.transform as RectTransform;
            if (text == null || badge == null || area == null || !BoundsIn(text, area, out var value)) continue;
            var corners = new Vector3[4]; badge.rectTransform.GetWorldCorners(corners);
            var badgeArea = new Bounds(area.InverseTransformPoint(corners[0]), Vector3.zero);
            foreach (var corner in corners) badgeArea.Encapsulate(area.InverseTransformPoint(corner));
            if (value.min.x < badgeArea.max.x - 1 && value.max.x > badgeArea.min.x + 1
                && value.min.y < badgeArea.max.y - 1 && value.max.y > badgeArea.min.y + 1)
                failures.Add(locale + "/hero card: progress overlaps level badge: " + text.text);
            if (value.min.x < area.rect.xMin - 1 || value.max.x > area.rect.xMax + 1)
                failures.Add(locale + "/hero card: progress exceeds card: " + text.text);
        }
    }

    static void AuditSkillRows(GameObject copy, string name, string locale, List<string> failures)
    {
        if (NewCodes.Contains(locale))
        {
            var owner = copy.GetComponentInChildren<SkillInfo>(true);
            if (owner == null || owner.skill_Name == null || owner.skill_Desc == null)
                failures.Add(locale + "/" + name + ": missing skill title or description owner");
            else
            {
                foreach (var text in new[] { owner.skill_Name, owner.skill_Desc, owner.exp_Value }.Where(t => t != null))
                {
                    text.ForceMeshUpdate(true, true);
                    var rect = text.rectTransform.rect;
                    if (text.isTextOverflowing || text.isTextTruncated
                        || (ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var drawn)
                            && (drawn.min.x < rect.xMin - 1 || drawn.max.x > rect.xMax + 1
                                || drawn.min.y < rect.yMin - 1 || drawn.max.y > rect.yMax + 1)))
                        failures.Add(locale + "/" + name + ": skill text exceeds its area: " + text.text);
                }
                var root = copy.transform as RectTransform;
                var close = copy.transform.Find("Popup_EquipmentItemInfo02_Blue/Popup03_Basic_Divided_Gradient_Blue/Button_Close") as RectTransform;
                if (root != null && close != null && BoundsIn(owner.skill_Name, root, out var title))
                {
                    var corners = new Vector3[4]; close.GetWorldCorners(corners);
                    var minimum = root.InverseTransformPoint(corners[0]);
                    var maximum = root.InverseTransformPoint(corners[2]);
                    if (title.min.x < maximum.x && title.max.x > minimum.x && title.min.y < maximum.y && title.max.y > minimum.y)
                        failures.Add(locale + "/" + name + ": skill title overlaps the close button");
                    if (owner.skill_LV != null && BoundsIn(owner.skill_LV, root, out var level)
                        && title.min.x < level.max.x && title.max.x > level.min.x && title.min.y < level.max.y && title.max.y > level.min.y)
                        failures.Add(locale + "/" + name + ": skill title overlaps its level");
                }
            }
        }
        foreach (var stat in copy.GetComponentsInChildren<SkillStat>(true))
        {
            var group = stat.GetComponent<CanvasGroup>();
            if (!stat.gameObject.activeInHierarchy || (group != null && group.alpha <= .001f) || stat.statName == null) continue;
            var parent = stat.transform as RectTransform;
            if (parent == null || !BoundsIn(stat.statName, parent, out var title)) continue;
            var rect = parent.rect;
            if (title.min.x < rect.xMin - 1 || title.max.x > rect.xMax + 1 || title.min.y < rect.yMin - 1 || title.max.y > rect.yMax + 1)
                failures.Add(locale + "/" + name + ": stat label exceeds its card: " + stat.statName.text);
            foreach (var value in new[] { stat.statValue, stat.statValue_Next })
            {
                if (value == null || !value.gameObject.activeInHierarchy || !BoundsIn(value, parent, out var number)) continue;
                if (number.min.x < rect.xMin - 1 || number.max.x > rect.xMax + 1 || number.min.y < rect.yMin - 1 || number.max.y > rect.yMax + 1)
                    failures.Add(locale + "/" + name + ": stat value exceeds its card: " + value.text);
                if (title.min.x < number.max.x && title.max.x > number.min.x && title.min.y < number.max.y && title.max.y > number.min.y)
                    failures.Add(locale + "/" + name + ": stat label overlaps value: " + stat.statName.text + " / " + value.text);
            }
            // Exercise a long value and upgrade delta through the production
            // owner after the actual data capture; never save this clone.
            stat.Refresh(stat.statName.text, "999.9%", "+999.9%");
            foreach (var text in new[] { stat.statName, stat.statValue, stat.statValue_Next })
                text?.GetComponent<UiTextStyle>()?.Apply(locale);
            Canvas.ForceUpdateCanvases();
            if (!BoundsIn(stat.statName, parent, out var stressTitle)) continue;
            foreach (var value in new[] { stat.statValue, stat.statValue_Next })
            {
                if (value == null || !value.gameObject.activeInHierarchy || !BoundsIn(value, parent, out var number)) continue;
                if (number.min.x < rect.xMin - 1 || number.max.x > rect.xMax + 1 || number.min.y < rect.yMin - 1 || number.max.y > rect.yMax + 1)
                    failures.Add(locale + "/" + name + ": long stat value exceeds its card: " + value.text);
                if (stressTitle.min.x < number.max.x && stressTitle.max.x > number.min.x && stressTitle.min.y < number.max.y && stressTitle.max.y > number.min.y)
                    failures.Add(locale + "/" + name + ": stat label overlaps long value: " + stat.statName.text + " / " + value.text);
            }
        }
    }

    static void AuditDropRows(GameObject copy, string locale, List<string> failures)
    {
        foreach (var row in copy.GetComponentsInChildren<ShopBoxDropInfoRow>(true))
        {
            if (!row.gameObject.activeInHierarchy || row.itemName == null || row.quantity == null) continue;
            var area = row.transform as RectTransform;
            if (area == null || !BoundsIn(row.itemName, area, out var nameBounds)) continue;
            if (ProjectSKoreanTypographyValidation.TryDrawingBounds(row.itemName, out var localName))
            {
                var textArea = row.itemName.rectTransform.rect;
                if (row.itemName.isTextOverflowing || localName.min.x < textArea.xMin - 1 || localName.max.x > textArea.xMax + 1
                    || localName.min.y < textArea.yMin - 1 || localName.max.y > textArea.yMax + 1)
                    failures.Add(locale + "/drop row: name exceeds text area: " + row.itemName.text);
            }
            var rect = area.rect;
            if (nameBounds.min.x < rect.xMin - 1 || nameBounds.max.x > rect.xMax + 1
                || nameBounds.min.y < rect.yMin - 1 || nameBounds.max.y > rect.yMax + 1)
                failures.Add(locale + "/drop row: name exceeds row: " + row.itemName.text);
            foreach (var other in new[] { row.quantity, row.probability })
            {
                if (other == null || !other.gameObject.activeInHierarchy || !BoundsIn(other, area, out var otherBounds)) continue;
                if (nameBounds.min.x < otherBounds.max.x - 1 && nameBounds.max.x > otherBounds.min.x + 1
                    && nameBounds.min.y < otherBounds.max.y - 1 && nameBounds.max.y > otherBounds.min.y + 1)
                    failures.Add(locale + "/drop row: name overlaps " + other.name + ": " + row.itemName.text);
            }
        }
    }

    static bool BoundsIn(TMP_Text text, RectTransform parent, out Bounds result)
    {
        text.ForceMeshUpdate(true, true);
        if (!ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var local)) { result = default; return false; }
        var a = parent.InverseTransformPoint(text.transform.TransformPoint(local.min));
        var b = parent.InverseTransformPoint(text.transform.TransformPoint(local.max));
        result = new Bounds(a, Vector3.zero); result.Encapsulate(b); return true;
    }

    public static void CaptureChoices()
    {
        const string output = "Logs/AdditionalLanguages/choice-captures";
        Directory.CreateDirectory(output);
        var report = new Report { unityVersion = Application.unityVersion };
        var actual = ProjectSLanguageCatalog.Load();
        var fixture = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(actual), fixture);
        var serialized = new SerializedObject(fixture); var rows = serialized.FindProperty("languages");
        for (int i = 0; i < rows.arraySize; i++)
        {
            var item = rows.GetArrayElementAtIndex(i);
            if (NewCodes.Contains(item.FindPropertyRelative("code").stringValue)) item.FindPropertyRelative("state").enumValueIndex = 1;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var cache = typeof(ProjectSLanguageCatalog).GetField("cached", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = LocalizationSettings.SelectedLocale;
        var fontModes = FreezeFontPopulation();
        try
        {
            cache.SetValue(null, fixture);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/UI/SelectEvent/RandomSkillFrame.prefab");
            var definitions = AssetDatabase.FindAssets("t:SkillDefinitionSO")
                .Select(g => AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d => d != null).GroupBy(d => "Skill_" + d.SkillId).ToDictionary(g => g.Key, g => g.First());
            var entries = new Dictionary<(string table, string key), TraitPresentationData>();
            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/Scripts/Skill/SkillDatas" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                var property = asset?.GetType().GetProperty("Presentation", BindingFlags.Instance | BindingFlags.Public);
                if (property?.PropertyType != typeof(TraitPresentationData)) continue;
                var data = (TraitPresentationData)property.GetValue(asset);
                if (!string.IsNullOrEmpty(data.Title.TableKey) && !string.IsNullOrEmpty(data.Title.Key))
                    entries[(data.Title.TableKey, data.Title.Key)] = data;
            }
            foreach (string code in NewCodes)
            foreach (var pair in entries.OrderBy(p => p.Key.table).ThenBy(p => p.Key.key))
            {
                string id = code + "/" + pair.Key.table + "/" + pair.Key.key;
                try
                {
                    var data = pair.Value;
                    definitions.TryGetValue(pair.Key.table, out var definition);
                    var value = new SkillChoicePresentationData(definition != null ? definition.Icon : null,
                        definition != null ? definition.IconColor : Color.white, data.PresentationType, data.Title,
                        data.Description, data.HighlightValue, data.HighlightValues, "0 >> 1", data.Rank);
                    Action<GameObject> bind = copy => {
                        var owner = copy.GetComponent<RandomSkillFrame>();
                        owner.Init(default, value, null);
                        string expected = LocalizationSettings.StringDatabase.GetTableEntry(data.Title.TableKey, data.Title.Key).Entry?.LocalizedValue;
                        if (string.IsNullOrEmpty(expected) || owner.title.text != expected)
                            throw new InvalidOperationException("Choice owner did not bind the selected String Table.");
                    };
                    Action<GameObject> audit = copy => {
                        var owner = copy.GetComponent<RandomSkillFrame>();
                        var parent = (RectTransform)copy.transform;
                        if (!BoundsIn(owner.title, parent, out var title) || !BoundsIn(owner.desc, parent, out var body)) return;
                        if (title.min.x < body.max.x && title.max.x > body.min.x && title.min.y < body.max.y && title.max.y > body.min.y)
                            report.failures.Add(id + ": choice title overlaps description");
                        foreach (var bounds in new[] { title, body })
                            if (bounds.min.x < parent.rect.xMin - 1 || bounds.max.x > parent.rect.xMax + 1
                                || bounds.min.y < parent.rect.yMin - 1 || bounds.max.y > parent.rect.yMax + 1)
                                report.failures.Add(id + ": choice text exceeds card");
                        if (code == "th" && pair.Key.key == "skill.water_cannon.trait.0.level.1.title")
                        {
                            var text = owner.title; text.ForceMeshUpdate(true, true);
                            ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var ink);
                            File.WriteAllLines(output + "/thai-mark-geometry.txt", new[] { "rect=" + text.rectTransform.rect, "metricInk=" + ink }
                                .Concat(text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(ch => ch.isVisible)
                                    .Select(ch => "U+" + ((int)ch.character).ToString("X4") + " origin=" + ch.origin
                                        + " baseline=" + ch.baseLine + " bottomLeft=" + ch.bottomLeft + " topRight=" + ch.topRight)));
                        }
                    };
                    var frame = ProjectSKoreanTypographyValidation.Render(prefab, id, code, "additional-choices", 1170, 900,
                        saveImage: false, bind: bind, afterRender: audit);
                    report.frames.Add(frame);
                    foreach (var text in frame.texts.Where(t => t.rendered && (t.boundsOverflow || t.controlBoundsOverflow || t.truncated)))
                        report.failures.Add(id + ": " + text.path + " = " + text.text);
                    if (pair.Key.key == "skill.sticky_corruption_ball.trait.0.level.1.title"
                        || pair.Key.key == "skill.flame_burst.trait.3.level.1.title"
                        || pair.Key.key == "skill.water_cannon.trait.0.level.1.title")
                    {
                        string sample = pair.Key.key.Contains("corruption") ? "long-title"
                            : pair.Key.key.Contains("water_cannon") ? "mark-title" : "long-description";
                        ProjectSKoreanTypographyValidation.Render(prefab, sample, code, "additional-choices", 1170, 900,
                            bind: bind, imageDirectory: output);
                    }
                }
                catch (Exception error) { report.failures.Add(id + ": " + error); }
            }
        }
        finally
        {
            cache.SetValue(null, actual); LocalizationSettings.SelectedLocale = previous;
            foreach (var (font, mode) in fontModes) if (font != null) font.atlasPopulationMode = mode;
            Object.DestroyImmediate(fixture);
            File.WriteAllText(output + "/report.json", JsonUtility.ToJson(report, true));
        }
    }

    // This popup is localized by its controller, not a LocalizeStringEvent. Use
    // the scene's serialized references and the production RefreshText method;
    // a Korean placeholder screenshot must never count as a localized capture.
    static void BindAccountReset(GameObject copy, PlayerAccountResetUI source)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var sourceRoot = (GameObject)typeof(PlayerAccountResetUI).GetField("confirmRoot", flags).GetValue(source);
        var fixture = new GameObject("Account reset binding fixture");
        fixture.SetActive(false);
        fixture.transform.SetParent(copy.transform, false);
        var controller = fixture.AddComponent<PlayerAccountResetUI>();
        foreach (var field in new[] { "confirmTitle", "confirmBody", "confirmButtonLabel", "cancelButtonLabel" })
        {
            var info = typeof(PlayerAccountResetUI).GetField(field, flags);
            var sourceText = (TMP_Text)info.GetValue(source);
            string path = AnimationUtility.CalculateTransformPath(sourceText.transform, sourceRoot.transform);
            var text = copy.transform.Find(path)?.GetComponent<TMP_Text>()
                ?? throw new InvalidOperationException("Reset confirmation reference not found: " + field);
            info.SetValue(controller, text);
        }
        foreach (var field in new[] { "resultTitle", "resultBody", "resultButtonLabel" })
        {
            var dummy = new GameObject(field, typeof(RectTransform), typeof(TextMeshProUGUI));
            dummy.transform.SetParent(fixture.transform, false);
            typeof(PlayerAccountResetUI).GetField(field, flags).SetValue(controller, dummy.GetComponent<TMP_Text>());
        }
        typeof(PlayerAccountResetUI).GetMethod("RefreshText", flags).Invoke(controller, null);
        foreach (var (field, key) in new[] { ("confirmTitle", "title"), ("confirmBody", "warning"),
            ("confirmButtonLabel", "confirm"), ("cancelButtonLabel", "cancel") })
        {
            var text = (TMP_Text)typeof(PlayerAccountResetUI).GetField(field, flags).GetValue(controller);
            string expected = LocalizationSettings.StringDatabase.GetTableEntry("ButtomUI", "accountReset." + key).Entry?.LocalizedValue;
            if (string.IsNullOrEmpty(expected) || text.text != expected)
                throw new InvalidOperationException("Reset controller did not bind the selected String Table: " + field);
        }
    }

#if UNITY_INCLUDE_TESTS
    sealed class DeferredTestTables : ITableProvider
    {
        readonly List<Action<bool>> finish = new();
        public UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<T> ProvideTableAsync<T>(string name, Locale locale)
            where T : UnityEngine.Localization.Tables.LocalizationTable
        {
            var table = AssetDatabase.LoadAssetAtPath<T>("Assets/_Locale/Tables/" + name + "_" + locale.Identifier.Code + ".asset");
            var operation = new DeferredTestTable<T>(table);
            finish.Add(operation.Finish);
            return UnityEngine.AddressableAssets.Addressables.ResourceManager.StartOperation(operation, default);
        }
        public void Finish(bool success = true)
        {
            var actions = finish.ToArray(); finish.Clear();
            foreach (var action in actions) action(success);
        }
    }
    sealed class DeferredTestTable<T> : UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationBase<T>
        where T : UnityEngine.Localization.Tables.LocalizationTable
    {
        readonly T table;
        bool finished;
        public DeferredTestTable(T table) { this.table = table; }
        protected override void Execute() { }
        public void Finish(bool success)
        {
            if (finished) return;
            finished = true;
            Complete(success ? table : null, success, success ? null : "ProjectS expected deferred table failure");
        }
    }

    public static IEnumerator VerifyInitialLabelLoadFailure()
    {
        var fixture = new KoreanTypographyLifecyclePlayModeTests(); fixture.SetUp();
        var previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        var previousHandler = UnityEngine.ResourceManagement.ResourceManager.ExceptionHandler;
        var provider = new DeferredTestTables(); var fontModes = FreezeFontPopulation();
        GameObject root = null;
        try
        {
            UnityEngine.ResourceManagement.ResourceManager.ExceptionHandler = (handle, error) => {
                if (error == null || !error.ToString().Contains("ProjectS expected deferred table failure"))
                    previousHandler?.Invoke(handle, error);
            };
            LocalizationSettings.StringDatabase.TableProvider = provider;
            root = new GameObject("Failed localization fixture", typeof(RectTransform), typeof(Canvas)); root.SetActive(false);
            var child = new GameObject("Direct localized text", typeof(RectTransform), typeof(TextMeshProUGUI));
            child.transform.SetParent(root.transform, false);
            var label = child.GetComponent<TMP_Text>(); label.text = "Help";
            var style = child.AddComponent<UiTextStyle>();
            typeof(UiTextStyle).GetField("role", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(style, UiTextRole.Action);
            var localizer = child.AddComponent<LocalizeStringEvent>();
            localizer.StringReference = new LocalizedString("ButtomUI", "settings.help");
            var setter = (UnityEngine.Events.UnityAction<string>)Delegate.CreateDelegate(
                typeof(UnityEngine.Events.UnityAction<string>), label, typeof(TMP_Text).GetProperty("text").GetSetMethod());
            UnityEditor.Events.UnityEventTools.AddPersistentListener(localizer.OnUpdateString, setter);
            root.SetActive(true);
            NUnit.Framework.Assert.That(label.enabled, NUnit.Framework.Is.False);
            yield return null;
            // The custom provider is deliberately still pending. A failed
            // operation handle tests the completion callback independently of
            // Unity's separate provider-to-Addressables fallback chain.
            var failed = UnityEngine.AddressableAssets.Addressables.ResourceManager
                .CreateCompletedOperation<LocalizedStringDatabase.TableEntryResult>(default, "ProjectS expected deferred table failure");
            try
            {
                NUnit.Framework.Assert.That(failed.Status, NUnit.Framework.Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Failed));
                typeof(UiTextStyle).GetMethod("InitialStringLoadCompleted", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(style, new object[] { failed });
            }
            finally { UnityEngine.AddressableAssets.Addressables.Release(failed); }
            yield return null;
            NUnit.Framework.Assert.That(label.enabled, NUnit.Framework.Is.True, "A failed table must not hide the label forever.");
        }
        finally
        {
            if (root != null) Object.DestroyImmediate(root);
            provider.Finish();
            LocalizationSettings.StringDatabase.TableProvider = previousProvider;
            UnityEngine.ResourceManagement.ResourceManager.ExceptionHandler = previousHandler;
            foreach (var (font, mode) in fontModes) if (font != null) font.atlasPopulationMode = mode;
            fixture.TearDown();
        }
    }

    public static IEnumerator VerifyInitialLabelRecovery()
    {
        var fixture = new KoreanTypographyLifecyclePlayModeTests(); fixture.SetUp();
        var previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        var provider = new DeferredTestTables();
        var fontModes = FreezeFontPopulation();
        GameObject root = null;
        try
        {
            LocalizationSettings.StringDatabase.TableProvider = provider;
            root = new GameObject("Deferred localization fixture", typeof(RectTransform), typeof(Canvas));
            root.SetActive(false);
            var child = new GameObject("Direct localized text", typeof(RectTransform), typeof(TextMeshProUGUI));
            child.transform.SetParent(root.transform, false);
            var label = child.GetComponent<TMP_Text>(); label.text = "Help";
            var style = child.AddComponent<UiTextStyle>();
            typeof(UiTextStyle).GetField("role", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(style, UiTextRole.Action);
            var localizer = child.AddComponent<LocalizeStringEvent>();
            localizer.StringReference = new LocalizedString("ButtomUI", "settings.help");
            var setter = (UnityEngine.Events.UnityAction<string>)Delegate.CreateDelegate(
                typeof(UnityEngine.Events.UnityAction<string>), label, typeof(TMP_Text).GetProperty("text").GetSetMethod());
            UnityEditor.Events.UnityEventTools.AddPersistentListener(localizer.OnUpdateString, setter);
            root.SetActive(true);
            NUnit.Framework.Assert.That(label.enabled, NUnit.Framework.Is.False, "An unresolved first string is not rendered with the authored font.");
            localizer.enabled = false;
            yield return null; yield return null;
            NUnit.Framework.Assert.That(label.enabled, NUnit.Framework.Is.True, "Disabling the localizer must not hide the label forever.");
            NUnit.Framework.Assert.That(label.font, NUnit.Framework.Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Action, "ko")));
            provider.Finish();
            localizer.enabled = true;
            yield return null;
            provider.Finish();
            yield return null; yield return null;
            NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo("고객지원"));
            NUnit.Framework.Assert.That(label.enabled, NUnit.Framework.Is.True);
        }
        finally
        {
            if (root != null) Object.DestroyImmediate(root);
            provider.Finish();
            LocalizationSettings.StringDatabase.TableProvider = previousProvider;
            foreach (var (font, mode) in fontModes) if (font != null) font.atlasPopulationMode = mode;
            fixture.TearDown();
        }
    }

    public static IEnumerator VerifyElevenLocaleRuntimeRoundTrips() => VerifyRuntimeRoundTrips(false);
    public static IEnumerator VerifyHiddenLocaleReactivation() => VerifyRuntimeRoundTrips(true);

    static IEnumerator VerifyRuntimeRoundTrips(bool hiddenOnly)
    {
        var actual = ProjectSLanguageCatalog.Load();
        bool actualReleased = NewCodes.All(code => actual.Find(code)?.State == ProjectSLanguageState.Released);
        var fixture = actualReleased ? actual : ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        if (!actualReleased)
        {
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(actual), fixture);
            var serialized = new SerializedObject(fixture); var rows = serialized.FindProperty("languages");
            for (int i = 0; i < rows.arraySize; i++)
                if (NewCodes.Contains(rows.GetArrayElementAtIndex(i).FindPropertyRelative("code").stringValue))
                    rows.GetArrayElementAtIndex(i).FindPropertyRelative("state").enumValueIndex = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        File.WriteAllText("Logs/AdditionalLanguages/runtime-catalog-source.txt", actualReleased ? "Project catalog\n" : "In-memory release candidate\n");
        var cache = typeof(ProjectSLanguageCatalog).GetField("cached", BindingFlags.Static | BindingFlags.NonPublic);
        var previousLocale = LocalizationSettings.SelectedLocale;
        int previousTargetFrameRate = Application.targetFrameRate;
        int previousVSync = QualitySettings.vSyncCount;
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        bool hadPreference = PlayerPrefs.HasKey("selected-locale");
        string preference = PlayerPrefs.GetString("selected-locale");
        var fontModes = FreezeFontPopulation();
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var root = new GameObject("Eleven locale runtime fixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.SetActive(false);
        Action<Locale> callback = null;
        var transitions = new List<string>();
        var transitionTimings = new List<string>();
        var missingGlyphs = new HashSet<string>();
        string phase = "setup";
        TMP_Text.MissingCharacterEventCallback glyphCallback = (unicode, _, __, font, text) => {
            if (text == null) return;
            var ownerScene = text.gameObject.scene;
            bool preview = ownerScene.IsValid() && EditorSceneManager.IsPreviewScene(ownerScene);
            bool fixtureText = text.transform.IsChildOf(root.transform);
            string code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "none";
            missingGlyphs.Add($"phase={phase}; locale={code}; preview={preview}; fixture={fixtureText}; active={text.gameObject.activeInHierarchy}; "
                + $"font={font?.name}; U+{unicode:X4}; path={ProjectSKoreanTypographyValidation.PathOf(text.transform)}");
        };
        TMP_Text.OnMissingCharacter += glyphCallback;
        try
        {
            cache.SetValue(null, fixture);
            var source = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SettingUI>(true))
                .First(s => s.selectedLanguageLabel != null);
            // The source preview is only an authoring template. Keep its own
            // canvases and localization listeners out of the runtime fixture.
            foreach (var sceneRoot in scene.GetRootGameObjects()) sceneRoot.SetActive(false);
            var copy = Object.Instantiate(source.gameObject, root.transform);
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)
                    && !(behaviour is LocalizeStringEvent)) behaviour.enabled = false;
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            var settings = copy.GetComponent<SettingUI>(); settings.EnsureLanguageRows();
            // Cover Unity Localization's normal TMP property setter listener.
            var propertyObject = Object.Instantiate(copy.transform.Find(
                "Popup08_Topbar_Divided/Button_Help/Text (TMP)").gameObject, root.transform);
            propertyObject.name = "Property-setter localization";
            var propertyText = propertyObject.GetComponent<TMP_Text>();
            var propertyLocalizer = propertyObject.GetComponent<LocalizeStringEvent>();
            propertyText.text = "Help";
            propertyLocalizer.enabled = false;
            var propertyEvent = propertyLocalizer.OnUpdateString;
            while (propertyEvent.GetPersistentEventCount() > 0)
                UnityEditor.Events.UnityEventTools.RemovePersistentListener(propertyEvent, 0);
            var setter = (UnityEngine.Events.UnityAction<string>)Delegate.CreateDelegate(
                typeof(UnityEngine.Events.UnityAction<string>), propertyText,
                typeof(TMP_Text).GetProperty("text").GetSetMethod());
            UnityEditor.Events.UnityEventTools.AddPersistentListener(propertyEvent, setter);
            NUnit.Framework.Assert.That(propertyEvent.GetPersistentMethodName(0), NUnit.Framework.Is.EqualTo("set_text"));
            // Exercise the real parent font manager during localization.
            root.AddComponent<LocalizedFontManager>();
            var manager = root.AddComponent<GameManager>(); manager.enabled = false; manager.settingUI = settings;
            var method = typeof(GameManager).GetMethod("OnLocaleChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            callback = locale => method.Invoke(manager, new object[] { locale });
            LocalizationSettings.SelectedLocaleChanged += callback;
            root.SetActive(true); copy.SetActive(true); yield return null;
            propertyLocalizer.enabled = true; yield return null;
            string[] codes = fixture.Languages.Where(l => l.State == ProjectSLanguageState.Released).Select(l => l.Code).ToArray();
            NUnit.Framework.Assert.That(codes.Length, NUnit.Framework.Is.EqualTo(11));
            NUnit.Framework.Assert.That(settings.buttons.Select(b => b.LocaleCode), NUnit.Framework.Is.EquivalentTo(codes));
            int count = settings.buttons.Length; settings.EnsureLanguageRows();
            NUnit.Framework.Assert.That(settings.buttons.Length, NUnit.Framework.Is.EqualTo(count));
            const string helpPath = "Popup08_Topbar_Divided/Button_Help/Text (TMP)";
            var label = copy.transform.Find(helpPath).GetComponent<TMP_Text>();
            var expected = new Dictionary<string, string>();
            var initialization = LocalizationSettings.InitializationOperation;
            yield return initialization;
            NUnit.Framework.Assert.That(initialization.Status, NUnit.Framework.Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded),
                "Unity Localization initialization must finish before the round-trip test.");
            foreach (string code in codes)
            {
                var table = LocalizationSettings.StringDatabase.GetTableAsync("ButtomUI", LocalizationSettings.AvailableLocales.GetLocale(code));
                yield return table;
                NUnit.Framework.Assert.That(table.Status, NUnit.Framework.Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded), code);
                expected[code] = table.Result.GetEntry("settings.help").LocalizedValue;
            }
            if (!hiddenOnly)
            {
            foreach (string from in codes)
            foreach (string to in codes.Where(c => c != from))
            {
                phase = "direct " + from + " -> " + to;
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(from);
                float deadline = Time.realtimeSinceStartup + 5;
                while ((label.text != expected[from] || settings.selectedLanguageLabel.text != fixture.Find(from).PickerLabel)
                    && Time.realtimeSinceStartup < deadline) yield return null;
                NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo(expected[from]), "source locale " + from);
                NUnit.Framework.Assert.That(settings.selectedLanguageLabel.text, NUnit.Framework.Is.EqualTo(fixture.Find(from).PickerLabel), "source selection " + from);
                var button = settings.buttons.Single(b => b.LocaleCode == to);
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                int startFrame = Time.frameCount;
                button.SelectLocale();
                long returned = System.Diagnostics.Stopwatch.GetTimestamp();
                deadline = Time.realtimeSinceStartup + 5;
                while ((label.text != expected[to] || settings.selectedLanguageLabel.text != fixture.Find(to).PickerLabel)
                    && Time.realtimeSinceStartup < deadline) yield return null;
                double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
                transitionTimings.Add(from + " -> " + to + "; ms="
                    + elapsedMs.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + "; call_ms=" + ((returned - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency)
                        .ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + "; frames=" + (Time.frameCount - startFrame));
                NUnit.Framework.Assert.That(ProjectSLocalization.SelectedCode, NUnit.Framework.Is.EqualTo(to));
                NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo(expected[to]), from + " -> " + to);
                NUnit.Framework.Assert.That(label.font, NUnit.Framework.Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Action, to)));
                NUnit.Framework.Assert.That(settings.selectedLanguageLabel.text, NUnit.Framework.Is.EqualTo(fixture.Find(to).PickerLabel));
                NUnit.Framework.Assert.That(propertyText.text, NUnit.Framework.Is.EqualTo(expected[to]));
                NUnit.Framework.Assert.That(propertyText.font,
                    NUnit.Framework.Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Action, to)), "property setter " + to);
                var selectedStyle = settings.selectedLanguageLabel.GetComponent<UiTextStyle>();
                NUnit.Framework.Assert.That(settings.selectedLanguageLabel.font,
                    NUnit.Framework.Is.SameAs(UiTypographyTheme.Current.GetFont(selectedStyle.Role, to)), "selected language typeface " + to);
                copy.SetActive(false); copy.SetActive(true); yield return null;
                NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo(expected[to]));
                transitions.Add(from + " -> " + to);
            }
            }
            if (!hiddenOnly)
            {
                File.WriteAllLines("Logs/AdditionalLanguages/runtime-transitions.txt", transitions);
                File.WriteAllLines("Logs/AdditionalLanguages/runtime-transition-timings.txt", transitionTimings);
            }
            phase = "hidden reactivate";
            var hiddenTrace = new List<string>();
            void TraceHidden(string step)
            {
                var probe = copy.transform.Find("Popup08_Topbar_Divided/Top/Group_Setting/Text_Title").GetComponent<TMP_Text>();
                var style = probe.GetComponent<UiTextStyle>();
                var localizer = (LocalizeStringEvent)typeof(UiTextStyle).GetField("boundLocalizer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(style);
                var handle = localizer != null ? localizer.StringReference.CurrentLoadingOperationHandle : default;
                string table = handle.IsValid() && handle.IsDone && handle.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded
                    ? handle.Result.Table?.LocaleIdentifier.Code : "not-ready";
                hiddenTrace.Add(step + "; text=" + probe.text + "; font=" + probe.font?.name
                    + "; bound=" + (localizer != null) + "; localizerActive=" + (localizer != null && localizer.isActiveAndEnabled)
                    + "; table=" + table);
            }
            settings.buttons.Single(b => b.LocaleCode == "th").SelectLocale();
            float hiddenDeadline = Time.realtimeSinceStartup + 5;
            while (label.text != expected["th"] && Time.realtimeSinceStartup < hiddenDeadline) yield return null;
            NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo(expected["th"]));
            TraceHidden("before hide");
            copy.SetActive(false);
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("en");
            var hiddenInitialization = LocalizationSettings.InitializationOperation;
            yield return hiddenInitialization;
            NUnit.Framework.Assert.That(hiddenInitialization.Status,
                NUnit.Framework.Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded));
            yield return null;
            TraceHidden("before show");
            copy.SetActive(true); TraceHidden("after show"); yield return null;
            TraceHidden("after first frame");
            File.WriteAllLines("Logs/AdditionalLanguages/hidden-reactivation-trace.txt", hiddenTrace);
            hiddenDeadline = Time.realtimeSinceStartup + 5;
            while (label.text != expected["en"] && Time.realtimeSinceStartup < hiddenDeadline) yield return null;
            NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo(expected["en"]));
            NUnit.Framework.Assert.That(label.font, NUnit.Framework.Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Action, "en")));
            if (hiddenOnly)
            {
                NUnit.Framework.Assert.That(missingGlyphs, NUnit.Framework.Is.Empty,
                    "Missing glyphs when reopening the settings screen: " + string.Join("; ", missingGlyphs.Take(5)));
                yield break;
            }
            settings.RefreshLanguage(null);
            NUnit.Framework.Assert.That(settings.selectedLanguageLabel.font,
                NUnit.Framework.Is.SameAs(UiTypographyTheme.Current.GetFont(
                    settings.selectedLanguageLabel.GetComponent<UiTextStyle>().Role, "en")));
            settings.RefreshLanguage(LocalizationSettings.SelectedLocale);
            // The native-name label is deliberately independent of the selected
            // locale. Exercise pinning, unpinning and reactivation in Play Mode.
            var languagePanel = copy.transform.Find("Language").gameObject;
            bool panelWasActive = languagePanel.activeSelf;
            languagePanel.SetActive(true); yield return null;
            var native = settings.buttons.Single(b => b.LocaleCode == "th")
                .GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "Native language");
            var nativeStyle = native.GetComponent<UiTextStyle>();
            NUnit.Framework.Assert.That(nativeStyle.isActiveAndEnabled, NUnit.Framework.Is.True);
            var thaiFont = UiTypographyTheme.Current.GetFont(UiTextRole.Label, "th");
            phase = "native label";
            NUnit.Framework.Assert.That(native.font, NUnit.Framework.Is.SameAs(thaiFont));
            string nativeName = native.text; native.text = "Language";
            nativeStyle.SetNativeLabelLocale(null);
            settings.buttons.Single(b => b.LocaleCode == "en").SelectLocale();
            var nativeInitialization = LocalizationSettings.InitializationOperation;
            yield return nativeInitialization;
            NUnit.Framework.Assert.That(nativeInitialization.Status, NUnit.Framework.Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded));
            yield return null;
            var englishFont = UiTypographyTheme.Current.GetFont(UiTextRole.Label, "en");
            float nativeDeadline = Time.realtimeSinceStartup + 5;
            while (native.font != englishFont && Time.realtimeSinceStartup < nativeDeadline) yield return null;
            NUnit.Framework.Assert.That(native.font, NUnit.Framework.Is.SameAs(englishFont));
            nativeStyle.SetNativeLabelLocale("th");
            native.text = nativeName;
            settings.buttons.Single(b => b.LocaleCode == "ja").SelectLocale();
            nativeInitialization = LocalizationSettings.InitializationOperation;
            yield return nativeInitialization;
            NUnit.Framework.Assert.That(nativeInitialization.Status, NUnit.Framework.Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded));
            yield return null;
            NUnit.Framework.Assert.That(native.font, NUnit.Framework.Is.SameAs(thaiFont));
            copy.SetActive(false); copy.SetActive(true); yield return null;
            NUnit.Framework.Assert.That(native.font, NUnit.Framework.Is.SameAs(thaiFont));
            languagePanel.SetActive(panelWasActive);
            foreach (string code in codes)
            {
                phase = "clone " + code;
                settings.buttons.Single(b => b.LocaleCode == code).SelectLocale();
                var font = UiTypographyTheme.Current.GetFont(UiTextRole.Action, code);
                float deadline = Time.realtimeSinceStartup + 5;
                while ((label.text != expected[code] || label.font != font
                    || settings.selectedLanguageLabel.text != fixture.Find(code).PickerLabel)
                    && Time.realtimeSinceStartup < deadline) yield return null;
                NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo(expected[code]), "before clone " + code);
                NUnit.Framework.Assert.That(label.font, NUnit.Framework.Is.SameAs(font), "before clone " + code);
                var clone = Object.Instantiate(copy, root.transform);
                try
                {
                    yield return null;
                    var cloneLabel = clone.transform.Find(helpPath).GetComponent<TMP_Text>();
                    deadline = Time.realtimeSinceStartup + 5;
                    while ((cloneLabel.text != expected[code] || cloneLabel.font != font)
                        && Time.realtimeSinceStartup < deadline) yield return null;
                    NUnit.Framework.Assert.That(cloneLabel.text, NUnit.Framework.Is.EqualTo(expected[code]), "cloned " + code);
                    NUnit.Framework.Assert.That(cloneLabel.font, NUnit.Framework.Is.SameAs(font), "cloned " + code);
                }
                finally { Object.DestroyImmediate(clone); }
            }

            // The monster popup is script-owned rather than directly connected
            // to a LocalizeStringEvent. Exercise its real owner and data too.
            var monsterSource = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonsterPopupUI>(true)).Single();
            var monsterHolder = new GameObject("Monster popup fixture", typeof(RectTransform));
            monsterHolder.transform.SetParent(root.transform, false); monsterHolder.SetActive(false);
            var monsterPopup = Object.Instantiate(monsterSource.gameObject, monsterHolder.transform).GetComponent<MonsterPopupUI>();
            foreach (var behaviour in monsterPopup.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)
                    && !(behaviour is LocalizeStringEvent) && !(behaviour is MonsterPopupUI)) behaviour.enabled = false;
            var monsters = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 11 }
                .Select(id => AssetDatabase.LoadAssetAtPath<MonsterData>($"Assets/Scripts/Monster/SO/MonsterData_{id}.asset")).ToArray();
            NUnit.Framework.Assert.That(monsters.All(m => m != null), NUnit.Framework.Is.True);
            monsterPopup.Open(monsters[0]); monsterHolder.SetActive(true); yield return null;
            var overflow = new List<string>();
            foreach (string code in codes)
            {
                phase = "monster " + code;
                var locale = LocalizationSettings.AvailableLocales.GetLocale(code);
                settings.buttons.Single(b => b.LocaleCode == code).SelectLocale(); yield return null;
                var table = LocalizationSettings.StringDatabase.GetTableAsync("Monster", locale);
                yield return table;
                NUnit.Framework.Assert.That(table.Status, NUnit.Framework.Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded));
                foreach (var monster in monsters)
                {
                    monsterPopup.Refresh(monster);
                    NUnit.Framework.Assert.That(monsterPopup.monsterName.text,
                        NUnit.Framework.Is.EqualTo(table.Result.GetEntry(monster.LocalizedName.Key).LocalizedValue));
                    NUnit.Framework.Assert.That(monsterPopup.monsterDesc.text,
                        NUnit.Framework.Is.EqualTo(table.Result.GetEntry(monster.LocalizedDescription.Key).LocalizedValue));
                    monsterPopup.monsterName.ForceMeshUpdate(); monsterPopup.monsterDesc.ForceMeshUpdate();
                    if (monsterPopup.monsterName.isTextOverflowing || monsterPopup.monsterDesc.isTextOverflowing)
                        overflow.Add(code + "/" + monster.LocalizedName.Key + ": name=" + monsterPopup.monsterName.isTextOverflowing
                            + "; description=" + monsterPopup.monsterDesc.isTextOverflowing
                            + "; font=" + monsterPopup.monsterName.font.name + "; size=" + monsterPopup.monsterName.fontSize
                            + "; rect=" + monsterPopup.monsterName.rectTransform.rect
                            + "; bounds=" + monsterPopup.monsterName.textBounds);
                }
            }
            File.WriteAllLines("Logs/AdditionalLanguages/runtime-monster-overflow.txt", overflow);
            NUnit.Framework.Assert.That(overflow, NUnit.Framework.Is.Empty,
                "Monster popup text exceeded its original or locale-calibrated area.");

            // Exercise the same listener registration and Button.onClick path
            // as GameManager.Start, including asynchronous locale warmup and
            // saving the selected language. Direct SelectLocale calls above
            // cover rapid callback races but do not prove that clicks are wired.
            typeof(GameManager).GetMethod("RegisterLanguageButtons", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(manager, null);
            var clickTimings = new List<string>();
            foreach (string code in codes)
            {
                phase = "button click " + code;
                var button = settings.buttons.Single(b => b.LocaleCode == code).GetComponent<Button>();
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                int firstFrame = Time.frameCount;
                button.onClick.Invoke();
                float deadline = Time.realtimeSinceStartup + 10;
                while ((ProjectSLocalization.SelectedCode != code || label.text != expected[code]
                    || settings.selectedLanguageLabel.text != fixture.Find(code).PickerLabel
                    || PlayerPrefs.GetString("selected-locale", "") != code) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                double milliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
                clickTimings.Add(code + "; ms=" + milliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + "; frames=" + (Time.frameCount - firstFrame));
                NUnit.Framework.Assert.That(ProjectSLocalization.SelectedCode, NUnit.Framework.Is.EqualTo(code), "click " + code);
                NUnit.Framework.Assert.That(label.text, NUnit.Framework.Is.EqualTo(expected[code]), "click copy " + code);
                NUnit.Framework.Assert.That(settings.selectedLanguageLabel.text, NUnit.Framework.Is.EqualTo(fixture.Find(code).PickerLabel));
                var selectedRow = settings.buttons.Single(b => b.LocaleCode == code);
                string flagPath = fixture.Find(code).FlagResourcePath;
                if (!string.IsNullOrEmpty(flagPath))
                {
                    var flag = Resources.Load<Sprite>(flagPath);
                    NUnit.Framework.Assert.That(flag, NUnit.Framework.Is.Not.Null, code);
                    NUnit.Framework.Assert.That(selectedRow.countryFlag.sprite, NUnit.Framework.Is.SameAs(flag), code);
                    NUnit.Framework.Assert.That(selectedRow.countryFlag.gameObject.activeSelf, NUnit.Framework.Is.True, code);
                    NUnit.Framework.Assert.That(settings.flag.sprite, NUnit.Framework.Is.SameAs(flag), "selected flag " + code);
                }
                NUnit.Framework.Assert.That(PlayerPrefs.GetString("selected-locale", ""), NUnit.Framework.Is.EqualTo(code));
            }
            File.WriteAllLines("Logs/AdditionalLanguages/runtime-picker-click-timings.txt", clickTimings);
            NUnit.Framework.Assert.That(missingGlyphs, NUnit.Framework.Is.Empty,
                "Missing glyphs during actual locale transitions: " + string.Join("; ", missingGlyphs.Take(5)));
        }
        finally
        {
            TMP_Text.OnMissingCharacter -= glyphCallback;
            File.WriteAllLines("Logs/AdditionalLanguages/runtime-glyph-context.txt", missingGlyphs.OrderBy(line => line));
            if (callback != null) LocalizationSettings.SelectedLocaleChanged -= callback;
            Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene);
            cache.SetValue(null, actual); LocalizationSettings.SelectedLocale = previousLocale;
            foreach (var (font, mode) in fontModes) if (font != null) font.atlasPopulationMode = mode;
            Application.targetFrameRate = previousTargetFrameRate; QualitySettings.vSyncCount = previousVSync;
            if (!actualReleased) Object.DestroyImmediate(fixture);
            if (hadPreference) PlayerPrefs.SetString("selected-locale", preference); else PlayerPrefs.DeleteKey("selected-locale");
            PlayerPrefs.Save();
        }
    }
    public static IEnumerator VerifyCodeMailLocaleCallbacks()
    {
        var fontModes = FreezeFontPopulation();
        var fixture = new KoreanTypographyLifecyclePlayModeTests();
        GameObject root = null;
        TMP_Text.MissingCharacterEventCallback callback = null;
        try
        {
            fixture.SetUp();
            // Subscribe and unsubscribe under the same temporary LocalizationSettings instance.
            root = new GameObject("Code mail lifecycle", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(LocalizedFontManager));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1170, 2532);
            var background = new GameObject("Preview background", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(root.transform, false);
            var backgroundRect = (RectTransform)background.transform;
            backgroundRect.anchorMin = Vector2.zero; backgroundRect.anchorMax = Vector2.one;
            backgroundRect.offsetMin = backgroundRect.offsetMax = Vector2.zero;
            background.GetComponent<Image>().color = new Color(.12f, .25f, .37f);
            var owner = new GameObject("Mailbox owner", typeof(RectTransform)); owner.SetActive(false); owner.transform.SetParent(root.transform, false);
            var mailbox = owner.AddComponent<MailUI>();
            var source = AssetDatabase.LoadAssetAtPath<MailList>("Assets/Scripts/UI/Mail/ListFrame03_Yellow.prefab");
            var row = Object.Instantiate(source, owner.transform);
            var title = new RemoteLocalizedMailText { code = "BOSS_SEASON_REWARD_TITLE", seasonNumber = 12 };
            var mail = new RemoteMail { mailId = "test", itemId = "gold", quantity = 1, title = title, expiresAt = 86400 };
            var reward = Resources.Load<MailRewardCatalog>("MailRewardCatalog")?.Find("gold");
            NUnit.Framework.Assert.That(reward, NUnit.Framework.Is.Not.Null);
            var missing = new List<string>();
            callback = (unicode, _, __, font, text) => {
                if (text == row.itemName) missing.Add(MailUI.SelectedLanguage + "/U+" + unicode.ToString("X4") + "/" + font?.name);
            };
            TMP_Text.OnMissingCharacter += callback;
            owner.SetActive(true);
            row.Bind(mail, reward, 1, null, null, null);
            root.GetComponent<LocalizedFontManager>().ApplyFonts(row.transform);
            typeof(MailUI).GetField("rows", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(mailbox, new[] { row });
            var languages = ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released).ToArray();
            for (int cycle = 0; cycle < 2; cycle++)
                foreach (var language in languages)
                {
                    title.code = "BOSS_SEASON_REWARD_TITLE";
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(language.Code);
                    yield return null;
                    row.itemName.ForceMeshUpdate(true, true);
                    NUnit.Framework.Assert.That(row.itemName.text, NUnit.Framework.Is.EqualTo(title.Get(language.Code)), language.Code);
                    NUnit.Framework.Assert.That(row.itemName.isTextOverflowing || row.itemName.isTextTruncated,
                        NUnit.Framework.Is.False, language.Code + ": " + row.itemName.text);
                    if (cycle == 0)
                    {
                        yield return new WaitForEndOfFrame();
                        var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
                        NUnit.Framework.Assert.That(screenshot, NUnit.Framework.Is.Not.Null);
                        var colors = new HashSet<Color32>();
                        var pixels = screenshot.GetPixels32();
                        for (int i = 0; i < pixels.Length && colors.Count < 16; i += 8) colors.Add(pixels[i]);
                        NUnit.Framework.Assert.That(colors.Count, NUnit.Framework.Is.GreaterThan(8), "Mailbox screenshot contains no visible UI.");
                        Directory.CreateDirectory("Logs/ServerValidationFix-2026-11-14/mail-screens");
                        File.WriteAllBytes("Logs/ServerValidationFix-2026-11-14/mail-screens/" + language.Code + "-boss.png", screenshot.EncodeToPNG());
                        Object.Destroy(screenshot);
                    }
                    foreach (string code in new[] { "MAIL_GIFT_THANKS", "MAIL_EVENT_GIFT", "MAIL_MAINTENANCE_GIFT", "MAIL_COMPENSATION" })
                    {
                        title.code = code;
                        row.RefreshLocale(1);
                        row.itemName.ForceMeshUpdate(true, true);
                        NUnit.Framework.Assert.That(row.itemName.text, NUnit.Framework.Is.EqualTo(title.Get(language.Code)), language.Code + "/" + code);
                        NUnit.Framework.Assert.That(row.itemName.isTextOverflowing || row.itemName.isTextTruncated,
                            NUnit.Framework.Is.False, language.Code + "/" + code + ": " + row.itemName.text);
                        if (cycle == 0)
                        {
                            yield return new WaitForEndOfFrame();
                            var messageImage = ScreenCapture.CaptureScreenshotAsTexture();
                            NUnit.Framework.Assert.That(messageImage, NUnit.Framework.Is.Not.Null);
                            Directory.CreateDirectory("Logs/ServerValidationFix-2026-11-14/mail-screens");
                            File.WriteAllBytes("Logs/ServerValidationFix-2026-11-14/mail-screens/" + language.Code + "-" + code + ".png", messageImage.EncodeToPNG());
                            Object.Destroy(messageImage);
                        }
                    }
                }
            NUnit.Framework.Assert.That(missing, NUnit.Framework.Is.Empty, string.Join(", ", missing));
        }
        finally
        {
            if (callback != null) TMP_Text.OnMissingCharacter -= callback;
            if (root != null) Object.DestroyImmediate(root);
            fixture.TearDown();
            foreach (var (font, mode) in fontModes) if (font != null) font.atlasPopulationMode = mode;
        }
    }
#endif
}
