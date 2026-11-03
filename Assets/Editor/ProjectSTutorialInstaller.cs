#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class ProjectSTutorialInstaller
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string Theme = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/Prefabs/";
    const string SequencePath = "Assets/Scripts/Tutorial/Content/TutorialSequence_v1.asset";
    const string Output = "Logs/Tutorial";
    static double nextPoll;
    static ProjectSTutorialInstaller() { EditorApplication.update += Poll; }
    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        const string request = "Library/Tutorial.request";
        if (!File.Exists(request)) return;
        string action = File.ReadAllText(request).Trim(); File.Delete(request);
        Directory.CreateDirectory(Output);
        try
        {
            if (action == "dump") Dump();
            else if (action == "install") Install();
            else if (action == "install-victory") InstallVictory();
            else if (action == "validate") Validate();
            else if (action == "reload-main") { EditorSceneManager.OpenScene(ScenePath); Validate(); }
            else if (action == "core-tests") ProjectSTutorialValidation.Core();
            else if (action == "play-tests") ProjectSTutorialValidation.Play();
            else if (action == "natural-play") ProjectSTutorialValidation.NaturalPlay();
            else if (action == "regressions") ProjectSTutorialValidation.Regressions();
            else throw new ArgumentException("Unknown tutorial request: " + action);
            File.WriteAllText(Output + "/" + (action == "natural-play" ? "natural-play-request" : action) + "-result.txt", "PASS " + DateTime.UtcNow.ToString("O"));
        }
        catch (Exception error)
        { File.WriteAllText(Output + "/" + action + "-result.txt", error.ToString()); Debug.LogException(error); }
    }
    static Scene Main()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("Open the original Main scene before installing the tutorial.");
        return scene;
    }
    static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
    static T One<T>(Scene scene) where T : Component
    {
        var values = All<T>(scene);
        if (values.Length != 1) throw new InvalidOperationException("Expected one " + typeof(T).Name + ", found " + values.Length);
        return values[0];
    }
    static string PathOf(Transform value) => value.parent == null ? value.name : PathOf(value.parent) + "/" + value.name;
    static GameObject At(Scene scene, string path) => All<Transform>(scene).Single(t => PathOf(t) == path).gameObject;
    static T Child<T>(GameObject root, string path) where T : Component
    {
        var value = root.transform.Find(path)?.GetComponent<T>();
        if (value == null) throw new InvalidOperationException("Missing authored asset reference " + root.name + "/" + path);
        return value;
    }
    static Object Ref(Object owner, string field) => new SerializedObject(owner).FindProperty(field).objectReferenceValue;
    static void Set(Object owner, string field, Object value)
    {
        var so = new SerializedObject(owner);
        var property = so.FindProperty(field) ?? throw new InvalidOperationException("Missing field " + field);
        property.objectReferenceValue = value; so.ApplyModifiedPropertiesWithoutUndo();
    }
    static void SetArray(Object owner, string field, IEnumerable<Object> values)
    {
        var list = values.ToArray(); var so = new SerializedObject(owner); var p = so.FindProperty(field);
        p.arraySize = list.Length;
        for (int i = 0; i < list.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
    static Object[] Refs(Object owner, string field)
    {
        var p = new SerializedObject(owner).FindProperty(field); var result = new Object[p.arraySize];
        for (int i = 0; i < result.Length; i++) result[i] = p.GetArrayElementAtIndex(i).objectReferenceValue;
        return result;
    }
    [MenuItem("Tools/ProjectS/Tutorial/Dump Main Bindings")]
    public static void Dump()
    {
        var scene = Main(); var result = new StringBuilder();
        result.AppendLine("Scene dirty: " + scene.isDirty);
        foreach (var component in All<MonoBehaviour>(scene))
            if (component != null && (component is GameRuntimeResetter || component is GameStartSetupManager
                || component is PlayerAimController || component is AimDragPad || component is WaveSliderUI
                || component is InGameTopSlider || component is HeroStatController || component is PauseController
                || component is StageScript || component is SkillProgressManager || component is GameSpeedButton || component is BottomFlushMenuControl))
            {
                result.AppendLine(component.GetType().Name + " " + PathOf(component.transform));
                var iterator = new SerializedObject(component).GetIterator();
                while (iterator.NextVisible(true))
                    if (iterator.propertyType == SerializedPropertyType.ObjectReference && iterator.objectReferenceValue is Component target)
                        result.AppendLine("  " + iterator.propertyPath + " -> " + PathOf(target.transform));
                    else if (iterator.propertyType == SerializedPropertyType.ObjectReference && iterator.objectReferenceValue is GameObject go)
                        result.AppendLine("  " + iterator.propertyPath + " -> " + PathOf(go.transform));
            }
        foreach (var button in All<Button>(scene))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentTarget(i) is PauseController || button.onClick.GetPersistentMethodName(i).Contains("AutoAim"))
                    result.AppendLine("BUTTON " + PathOf(button.transform) + " -> " + button.onClick.GetPersistentMethodName(i));
        foreach (var label in All<TMP_Text>(scene))
            if (PathOf(label.transform).Contains("PauseSafeArea") || PathOf(label.transform).Contains("InGameCanvas/ConfirmUI"))
                result.AppendLine("PAUSE " + PathOf(label.transform) + " = " + label.text);
        foreach (var toggle in All<Toggle>(scene))
            for (int i = 0; i < toggle.onValueChanged.GetPersistentEventCount(); i++)
                if (toggle.onValueChanged.GetPersistentMethodName(i).Contains("AutoAim"))
                    result.AppendLine("AUTOAIM " + PathOf(toggle.transform));
        foreach (var choice in All<ChoiceSkillManager>(scene))
        {
            var root = choice.thisObjectUI != null ? choice.thisObjectUI : choice.gameObject;
            result.AppendLine("CHOICE ROOT " + PathOf(root.transform));
            if (choice.resetButton_advertise != null) result.AppendLine("CHOICE REROLL " + PathOf(choice.resetButton_advertise.transform));
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                result.AppendLine("CHOICE " + PathOf(t));
        }
        foreach (var c in All<Canvas>(scene)) result.AppendLine("SORT " + PathOf(c.transform) + "=" + c.sortingOrder + " " + c.renderMode);
        foreach (string prefabName in new[] { "Tutorial_1", "Tutorial_2", "PopupDim_NetworkError" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "Prefabs_DemoScene_Panels/" + prefabName + ".prefab");
            foreach (var rect in prefab.GetComponentsInChildren<RectTransform>(true)) result.AppendLine("PREFAB " + PathOf(rect));
        }
        Directory.CreateDirectory(Output); File.WriteAllText(Output + "/bindings.txt", result.ToString());
    }

    [MenuItem("Tools/ProjectS/Tutorial/Install Tutorial in Main")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before installing.");
        Scene scene = Main();
        InstallTables();
        var sequence = InstallSequence();
        var canvas = At(scene, "UIRoot/Canvas").GetComponent<Canvas>();
        var dialogue = At(scene, "UIRoot/Canvas/Tutorial_1");
        var gesture = At(scene, "UIRoot/Canvas/Tutorial_2");
        var existing = All<MainTutorialHost>(scene);
        GameObject logic = existing.Length == 0 ? new GameObject("TutorialModule") : existing.Single().gameObject;
        SceneManager.MoveGameObjectToScene(logic, scene);
        T Component<T>() where T : Component => logic.GetComponent<T>() ?? logic.AddComponent<T>();
        var host = Component<MainTutorialHost>();
        var view = Component<TutorialOverlayView>();
        var router = Component<MainEntryRouter>();
        var replay = Component<MenuReplayAdapter>();
        var resetter = One<GameRuntimeResetter>(scene);
        var menu = One<BottomFlushMenuControl>(scene);
        var stage = One<StageScript>(scene);
        var pause = One<PauseController>(scene);
        var aim = One<AimDragPad>(scene);
        var top = One<InGameTopSlider>(scene);
        var wave = One<WaveSliderUI>(scene);
        var box = (Box_Health)Ref(resetter, "boxHealth");

        var next = PlacePrefab(dialogue.transform, "Button_Continue", "Prefabs_Component_Buttons/Button01_l_BtnText_Green.prefab");
        var help = PlacePrefab(canvas.transform, "Tutorial_Help", "Prefabs_Component_Buttons/Button01_s_BtnText_Blue.prefab");
        var network = PlacePrefab(canvas.transform, "Tutorial_NetworkError", "Prefabs_DemoScene_Panels/PopupDim_NetworkError.prefab");
        if (PrefabUtility.IsPartOfPrefabInstance(network))
            PrefabUtility.UnpackPrefabInstance(network, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        foreach (var item in network.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(item.gameObject);
        var pauseRoot = (GameObject)Ref(pause, "pauseRoot");
        var exit = PlacePrefab(pauseRoot.transform, "Tutorial_Exit", "Prefabs_Component_Buttons/Button01_s_BtnText_Blue.prefab");
        foreach (var target in new[] { next, help, exit, network.transform.Find("Button_Retry").gameObject })
        {
            // The downloaded demo panel supplies the artwork but has no functional Button.
            var button = target.GetComponent<Button>() ?? target.AddComponent<Button>();
            button.targetGraphic = target.GetComponent<Image>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
        }
        var exitOwner = exit.GetComponent<TutorialPauseExit>() ?? exit.AddComponent<TutorialPauseExit>();
        Set(exitOwner, "button", exit.GetComponent<Button>());
        Set(exitOwner, "label", Child<TMP_Text>(exit, "Text (TMP)"));
        Place((RectTransform)next.transform, new Vector2(.5f, .5f), new Vector2(0, -280), new Vector2(600, 140));
        Place((RectTransform)help.transform, new Vector2(1, 1), new Vector2(-190, -165), new Vector2(280, 90));
        Place((RectTransform)exit.transform, new Vector2(.5f, 0), new Vector2(0, 130), new Vector2(600, 110));
        Stretch((RectTransform)dialogue.transform); Stretch((RectTransform)gesture.transform); Stretch((RectTransform)network.transform);
        Place(Child<RectTransform>(dialogue, "BorderFrame"), new Vector2(.5f, .5f), new Vector2(-350, 20), new Vector2(275, 275));
        Place(Child<RectTransform>(gesture, "BubbleFrame02"), new Vector2(.5f, 1), new Vector2(0, -480), new Vector2(980, 160));
        Child<RectTransform>(gesture, "Image_Hand").sizeDelta = new Vector2(220, 220);

        BindView(view, dialogue, gesture, next, help, network, canvas, aim, top, box);
        Set(view, "lobbyStageButton", All<Button>(scene).Single(b => b.name == "Button_Stage"));
        Set(view, "dialogueArrow", dialogue.transform.Find("BubbleFrame02/Arrow").gameObject);
        Set(view, "choiceCanvas", At(scene, "UIRoot/Canvases/SkillChoiceCanvans").GetComponent<Canvas>());
        foreach (var root in new[] { dialogue, gesture, network, help, exit })
            foreach (var graphic in root.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        foreach (var root in new[] { next, help, exit }) root.GetComponent<Image>().raycastTarget = true;
        Child<Image>(network, "Dimed").raycastTarget = true;
        Child<Image>(network, "Button_Retry").raycastTarget = true;
        Child<Image>(dialogue, "Dimed").raycastTarget = true;
        foreach (var root in new[] { dialogue, gesture })
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                bool body = text == Child<TMP_Text>(dialogue, "BubbleFrame02/Text (TMP)")
                    || text == Child<TMP_Text>(gesture, "BubbleFrame02/Text (TMP)");
                Style(text, body ? UiTextRole.Body : UiTextRole.Action, body);
            }
        Style(Child<TMP_Text>(help, "Text (TMP)"), UiTextRole.Action, false);
        Style(Child<TMP_Text>(exit, "Text (TMP)"), UiTextRole.Action, false);
        Style(Child<TMP_Text>(network, "Text_Title"), UiTextRole.Title, false);
        Style(Child<TMP_Text>(network, "Text_Info"), UiTextRole.Body, false, false);
        Style(Child<TMP_Text>(network, "Button_Retry/Text (TMP)"), UiTextRole.Action, false);
        Child<TMP_Text>(dialogue, "BubbleFrame02/Text (TMP)").text = TutorialText.Entries.Single(e => e[0] == "wave.1")[1];
        Child<TMP_Text>(gesture, "BubbleFrame02/Text (TMP)").text = TutorialText.Entries.Single(e => e[0] == "hint.aim")[1];
        Child<TMP_Text>(next, "Text (TMP)").text = "로비로 이동";
        Child<TMP_Text>(help, "Text (TMP)").text = "다시 안내";
        Child<TMP_Text>(exit, "Text (TMP)").text = "타이틀로 돌아가기";
        Child<TMP_Text>(dialogue, "Button_Skip/Text (TMP)").text = "";
        Child<TMP_Text>(gesture, "Button/Text (TMP)").text = "";
        dialogue.transform.Find("Button_Skip").gameObject.SetActive(false);
        gesture.transform.Find("Button").gameObject.SetActive(false);

        // Author the existing marker prefab once; BindTutorialProgress never instantiates one.
        if (wave.markerIcon != null && !wave.markerIcon.gameObject.scene.IsValid())
        {
            var marker = (GameObject)PrefabUtility.InstantiatePrefab(wave.markerIcon.gameObject, wave.markerRoot);
            marker.name = "AuthoredBossMarker"; marker.SetActive(false);
            Set(wave, "markerIcon", marker.GetComponent<Image>());
        }
        EnsureVictory(scene, host, canvas);
        Set(host, "sequence", sequence); Set(host, "view", view); Set(host, "resetter", resetter);
        foreach (var pair in new[] {
            ("gameState", "gameStateManager"), ("spawner", "monsterSpawner"), ("skills", "skillManager"),
            ("traits", "skillTraitUpgradeManager"), ("choices", "choiceSkillManager"), ("hero", "heroManager"),
            ("level", "heroInGameLevel"), ("clock", "gameTimeManager"), ("box", "boxHealth") })
            Set(host, pair.Item1, Ref(resetter, pair.Item2));
        Set(host, "monsters", One<MonsterManager>(scene)); Set(host, "skillProgress", One<SkillProgressManager>(scene));
        Set(host, "choices", One<ChoiceSkillManager>(scene));
        Set(host, "heroStats", One<HeroStatController>(scene)); Set(host, "aim", One<PlayerAimController>(scene));
        Set(host, "aimPad", aim); Set(host, "waveHud", wave); Set(host, "topHud", top);
        Set(host, "skillHud", One<SkillFrame_s_Manager>(scene));
        Set(host, "stageImage", stage.StageImage); Set(host, "pause", pause); Set(host, "pauseExit", exit); Set(host, "menu", menu);
        var lobby = Refs(resetter, "lobbyRoots").Concat(Refs(menu, "contentRoots")).Where(x => x != null).Distinct().ToArray();
        var hidden = lobby.Concat(new Object[] { stage.gameObject, One<GameSpeedButton>(scene).gameObject,
            At(scene, "UIRoot/Canvases/SkillChoiceCanvans/Play_UI_ChoiceSkill/LabelLayer"),
            At(scene, "UIRoot/Canvases/SkillChoiceCanvans/Play_UI_ChoiceSkill/Title_Line02/Text_Title"),
            At(scene, "UIRoot/Canvases/SkillChoiceCanvans/Play_UI_ChoiceSkill/Title_Line02/TitleLine_Left"),
            At(scene, "UIRoot/Canvases/SkillChoiceCanvans/Play_UI_ChoiceSkill/Title_Line02/TitleLine_Right"),
            At(scene, "UIRoot/Canvases/SkillChoiceCanvans/Play_UI_ChoiceSkill/Title_Line02/FrameGroup/Button01_s_BtnIconText (1)"),
            At(scene, "UIRoot/Canvas/InGameCanvas/TestCanvas"),
            At(scene, "UIRoot/Canvas/InGameCanvas/PauseSafeArea/PauseLayoutRoot/TopLayout/BorderFrame_Round24_Dark (2)") }).ToList();
        var confirm = At(scene, "UIRoot/Canvas/InGameCanvas/ConfirmUI");
        foreach (var button in All<Button>(scene))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentTarget(i) == confirm) hidden.Add(button.gameObject);
        SetArray(host, "hiddenDuringTraining", hidden.Distinct());
        Set(router, "host", host); Set(router, "resetter", resetter); SetArray(router, "lobbyPresentationRoots", lobby);
        Set(replay, "host", host); Set(replay, "menu", menu);
        dialogue.transform.SetAsLastSibling(); gesture.transform.SetAsLastSibling(); help.transform.SetAsLastSibling(); network.transform.SetAsLastSibling();
        foreach (var root in new[] { dialogue, gesture, network, help, exit }) root.SetActive(false);
        host.Validate();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save Main tutorial bindings.");
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/installed-assets.txt", string.Join("\n", new[] {
            ScenePath, SequencePath, Theme + "Prefabs_DemoScene_Panels/Tutorial_1.prefab",
            Theme + "Prefabs_DemoScene_Panels/Tutorial_2.prefab",
            Theme + "Prefabs_Component_Buttons/Button01_l_BtnText_Green.prefab",
            Theme + "Prefabs_Component_Buttons/Button01_s_BtnText_Blue.prefab",
            Theme + "Prefabs_DemoScene_Panels/PopupDim_NetworkError.prefab" }));
    }

    [MenuItem("Tools/ProjectS/Tutorial/Install Victory Presentation")]
    public static void InstallVictory()
    {
        var scene = Main();
        InstallTables();
        EnsureVictory(scene, One<MainTutorialHost>(scene), At(scene, "UIRoot/Canvas").GetComponent<Canvas>());
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save tutorial victory.");
        Validate();
    }
    static void EnsureVictory(Scene scene, MainTutorialHost host, Canvas parentCanvas)
    {
        var existing = parentCanvas.transform.Find("Tutorial_Victory");
        if (existing != null)
        {
            Set(host, "victory", existing.GetComponent<TutorialVictoryView>());
            StyleVictoryTitle(Child<TMP_Text>(existing.gameObject, "MainIcon/Title_Ribbon04/Text_Title"));
            return;
        }
        var result = One<ResultManager>(scene);
        var root = new GameObject("Tutorial_Victory", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster), typeof(TutorialVictoryView));
        root.layer = parentCanvas.gameObject.layer; root.transform.SetParent(parentCanvas.transform, false);
        Stretch((RectTransform)root.transform);
        var sorting = root.GetComponent<Canvas>(); sorting.overrideSorting = true;
        sorting.sortingLayerID = parentCanvas.sortingLayerID; sorting.sortingOrder = 31000;
        var dim = Object.Instantiate(At(scene, "UIRoot/Canvas/Tutorial_1/Dimed"), root.transform, false);
        dim.name = "Dimmed"; Stretch((RectTransform)dim.transform); dim.SetActive(true);
        dim.GetComponent<Image>().raycastTarget = true;
        var icon = Object.Instantiate(result.resultIconAnim.gameObject, root.transform, false);
        icon.name = "MainIcon";
        foreach (var relay in icon.GetComponentsInChildren<ResultRewardAnimationEventRelay>(true)) Object.DestroyImmediate(relay);
        var iconRect = (RectTransform)icon.transform;
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(.5f, .5f);
        iconRect.anchoredPosition = new Vector2(0, 80);
        iconRect.localScale = Vector3.one; icon.SetActive(true);
        var animator = icon.GetComponent<Animator>();
        const string folder = "Assets/Scripts/Tutorial/Presentation/";
        var originalController = animator.runtimeAnimatorController;
        var sourceClip = originalController.animationClips.Distinct().Single();
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "TutorialVictory_Icon.anim");
        if (clip == null) { clip = Object.Instantiate(sourceClip); clip.name = "TutorialVictory_Icon"; AssetDatabase.CreateAsset(clip, folder + "TutorialVictory_Icon.anim"); }
        AnimationUtility.SetAnimationEvents(clip, Array.Empty<AnimationEvent>());
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(folder + "TutorialVictory.overrideController");
        if (controller == null) { controller = new AnimatorOverrideController(originalController); AssetDatabase.CreateAsset(controller, folder + "TutorialVictory.overrideController"); }
        controller.ApplyOverrides(new[] { new KeyValuePair<AnimationClip, AnimationClip>(sourceClip, clip) });
        animator.runtimeAnimatorController = controller; animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        var badge = Child<Image>(icon, "Image_TitleBadge");
        badge.sprite = (Sprite)Ref(result, "victoryBadgeSprite"); badge.SetNativeSize();
        Child<Image>(icon, "Title_Ribbon04").sprite = (Sprite)Ref(result, "victoryRibbonSprite");
        var title = Child<TMP_Text>(icon, "Title_Ribbon04/Text_Title");
        StyleVictoryTitle(title);
        var effects = root.AddComponent<StageClearEffects>();
        EditorUtility.CopySerialized(Ref(result, "stageClearEffects"), effects);
        effects.PrepareVisuals(badge.rectTransform); effects.Stop();
        var view = root.GetComponent<TutorialVictoryView>();
        Set(view, "badgeAnimator", animator); Set(view, "effects", effects); Set(view, "badge", badge.rectTransform);
        Set(view, "title", title); Set(view, "group", root.GetComponent<CanvasGroup>());
        foreach (var graphic in icon.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        Set(host, "victory", view); root.SetActive(false);
        AssetDatabase.SaveAssets();
    }

    static void StyleVictoryTitle(TMP_Text title)
    {
        title.text = TutorialText.Get("victory.title"); title.enableAutoSizing = false;
        title.textWrappingMode = TextWrappingModes.Normal;
        var style = UiTextStyle.SetRole(title, UiTextRole.Display);
        style.Configure(UiTextSurface.Default); style.SetAlignment(TextAlignmentOptions.Center);
        foreach (string locale in new[] { "ko", "en", "ja" })
        {
            var profile = style.EditLocale(locale);
            profile.pointSize = locale == "ko" ? 80 : locale == "en" ? 48 : 72;
            profile.multiline = locale == "en"; profile.maximumLines = locale == "en" ? 2 : 1;
            profile.size = locale == "en" ? new Vector2(428.13f, 124) : Vector2.zero;
        }
        style.Apply();
    }

    static GameObject PlacePrefab(Transform parent, string name, string relativePath)
    {
        var existing = parent.Find(name);
        if (existing != null) return existing.gameObject;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + relativePath);
        if (prefab == null) throw new InvalidOperationException("Downloaded theme prefab is missing: " + relativePath);
        var value = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        value.name = name; return value;
    }
    static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    { rect.anchorMin = rect.anchorMax = anchor; rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = Vector3.one; }
    static void Stretch(RectTransform rect)
    { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; rect.localScale = Vector3.one; }
    static void Style(TMP_Text text, UiTextRole role, bool light, bool stretchLabel = true)
    {
        // New tutorial text only. Existing HUD exceptions and approved language profiles stay in place.
        if (stretchLabel && role != UiTextRole.Title)
        {
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(36, 20); text.rectTransform.offsetMax = new Vector2(-36, -20);
        }
        text.enableAutoSizing = false; text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        var style = UiTextStyle.SetRole(text, role);
        style.Configure(light ? UiTextSurface.Light : UiTextSurface.Default);
        style.SetAlignment(TextAlignmentOptions.Center);
        foreach (string locale in new[] { "ko", "en", "ja" })
        {
            var profile = style.EditLocale(locale);
            profile.pointSize = role == UiTextRole.Title ? (locale == "ja" ? 52 : 56)
                : role == UiTextRole.Action ? (locale == "en" ? 44 : locale == "ja" ? 40 : 42)
                : (locale == "en" ? 40 : 38);
            profile.alignment = TextAlignmentOptions.Center;
            profile.multiline = true; profile.maximumLines = 2;
        }
        style.Apply(); EditorUtility.SetDirty(style);
    }
    static void BindView(TutorialOverlayView view, GameObject dialogue, GameObject gesture, GameObject next,
        GameObject help, GameObject network, Canvas canvas, AimDragPad aim, InGameTopSlider top, Box_Health box)
    {
        Set(view, "dialogueRoot", dialogue); Set(view, "gestureRoot", gesture); Set(view, "canvas", canvas);
        Set(view, "portraitRoot", dialogue.transform.Find("BorderFrame").gameObject);
        Set(view, "legacySkipRoot", dialogue.transform.Find("Button_Skip").gameObject);
        Set(view, "legacyPlayRoot", gesture.transform.Find("Button").gameObject);
        Set(view, "dialogueBubble", Child<RectTransform>(dialogue, "BubbleFrame02"));
        Set(view, "gestureBubble", Child<RectTransform>(gesture, "BubbleFrame02"));
        Set(view, "hand", Child<RectTransform>(gesture, "Image_Hand"));
        Set(view, "dragGuide", EnsureDragGuide(gesture));
        Set(view, "dialogueText", Child<TMP_Text>(dialogue, "BubbleFrame02/Text (TMP)"));
        Set(view, "gestureText", Child<TMP_Text>(gesture, "BubbleFrame02/Text (TMP)"));
        Set(view, "dialogueDim", Child<Image>(dialogue, "Dimed")); Set(view, "gestureDim", Child<Image>(gesture, "Dimed"));
        Set(view, "continueButton", next.GetComponent<Button>()); Set(view, "continueLabel", Child<TMP_Text>(next, "Text (TMP)"));
        Set(view, "helpButton", help.GetComponent<Button>()); Set(view, "helpLabel", Child<TMP_Text>(help, "Text (TMP)"));
        Set(view, "networkRoot", network); Set(view, "networkTitle", Child<TMP_Text>(network, "Text_Title"));
        Set(view, "networkBody", Child<TMP_Text>(network, "Text_Info"));
        Set(view, "networkRetryButton", Child<Button>(network, "Button_Retry"));
        Set(view, "networkRetryLabel", Child<TMP_Text>(network, "Button_Retry/Text (TMP)"));
        Set(view, "aimTarget", aim.transform); Set(view, "expTarget", top.exp_Slider.transform);
        Set(view, "boxHpTarget", box.healthSlider.transform);
    }
    static RectTransform EnsureDragGuide(GameObject gesture)
    {
        var root = gesture.transform.Find("DragGuide") as RectTransform;
        if (root == null)
        {
            root = new GameObject("DragGuide", typeof(RectTransform)).GetComponent<RectTransform>();
            root.gameObject.layer = gesture.layer; root.SetParent(gesture.transform, false);
        }
        root.sizeDelta = new Vector2(770, 72);
        const string sprites = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/ResourcesData/Sprites/Components/";
        Image Part(string name, string sprite, Vector2 size, Vector2 position, Color color)
        {
            var image = root.Find(name)?.GetComponent<Image>();
            if (image == null)
            {
                image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                image.gameObject.layer = gesture.layer; image.transform.SetParent(root, false);
            }
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(sprites + sprite);
            image.raycastTarget = false; image.preserveAspect = true; image.color = color;
            image.rectTransform.sizeDelta = size; image.rectTransform.anchoredPosition = position;
            var outline = image.GetComponent<Outline>() ?? image.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.06f, .1f, .14f, 1); outline.effectDistance = new Vector2(2, -2);
            return image;
        }
        // Repeat the existing divider's full middle dash at its original 2.5x scale.
        // Crop UVs only; the downloaded texture itself stays unchanged.
        var dashTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(sprites + "Frame/CardFrame04_Bg_DividerLine.png");
        for (int index = 0; index < 8; index++)
        {
            string name = index == 0 ? "Drag_Track" : "Drag_Track_" + (index + 1);
            var part = root.Find(name) as RectTransform;
            if (part == null)
            {
                part = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                part.gameObject.layer = gesture.layer; part.SetParent(root, false);
            }
            var oldImage = part.GetComponent<Image>();
            if (oldImage != null) Object.DestroyImmediate(oldImage);
            var dash = part.GetComponent<RawImage>() ?? part.gameObject.AddComponent<RawImage>();
            dash.texture = dashTexture; dash.uvRect = new Rect(23f / 68f, 0, 22f / 68f, 1);
            dash.color = new Color(.48f, .84f, 1, 1); dash.raycastTarget = false;
            part.sizeDelta = new Vector2(55, 17.5f);
            part.anchoredPosition = new Vector2(-297.5f + index * 85, 0);
            part.SetSiblingIndex(index);
            var outline = part.GetComponent<Outline>() ?? part.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.06f, .1f, .14f, 1); outline.effectDistance = new Vector2(2, -2);
        }
        foreach (string direction in new[] { "Left", "Right" })
            Part("Arrow_" + direction, "Icon_PictoIcons/256/PictoIcon_Arrow_" + direction + "_2.Png",
                new Vector2(72, 72), new Vector2(direction == "Left" ? -349 : 349, 0), Color.white);
        root.gameObject.SetActive(false);
        return root;
    }
    static void InstallTables()
    {
        const string directory = "Assets/_Locale/Tutorial";
        Directory.CreateDirectory(directory); AssetDatabase.Refresh();
        var collection = LocalizationEditorSettings.GetStringTableCollection(TutorialText.Table)
            ?? LocalizationEditorSettings.CreateStringTableCollection(TutorialText.Table, directory,
                LocalizationEditorSettings.GetLocales().Where(l => l.Identifier.Code == "ko" || l.Identifier.Code == "en" || l.Identifier.Code == "ja").ToList());
        foreach (var table in collection.StringTables)
        {
            int column = table.LocaleIdentifier.Code == "ko" ? 1 : table.LocaleIdentifier.Code == "ja" ? 3 : 2;
            foreach (var row in TutorialText.Entries)
            {
                var entry = table.GetEntry(row[0]);
                if (entry == null) table.AddEntry(row[0], row[column]);
                else if (row[0] == "victory.title") entry.Value = row[column];
            }
            EditorUtility.SetDirty(table); AssetDatabase.SaveAssetIfDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData); AssetDatabase.SaveAssetIfDirty(collection.SharedData);
        EditorUtility.SetDirty(collection); AssetDatabase.SaveAssetIfDirty(collection);
    }
    static TutorialSequence InstallSequence()
    {
        var existing = AssetDatabase.LoadAssetAtPath<TutorialSequence>(SequencePath);
        if (existing != null) { existing.Validate(); return existing; }
        var value = ScriptableObject.CreateInstance<TutorialSequence>();
        var basic = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/MonsterData_0.asset");
        var fast = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/MonsterData_1.asset");
        var boss = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/Boss_01.asset");
        value.practiceMonster = basic;
        value.background = AssetDatabase.LoadAllAssetsAtPath("Assets/OriginSprite/Stage/1.png").OfType<Sprite>().Single(sprite =>
        { AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string _, out long id); return id == -855298285791758126; });
        value.waves = new TutorialSequence.Wave[5];
        for (int wave = 0; wave < 5; wave++)
        {
            int count = TutorialCatalog.WaveEnemyCounts[wave];
            var spawns = new TutorialSequence.Spawn[count];
            for (int i = 0; i < count; i++)
            {
                bool isBoss = wave == 4 && i == 10;
                int exp = TutorialCatalog.WaveExperience[wave] / count + (i < TutorialCatalog.WaveExperience[wave] % count ? 1 : 0);
                float x = wave == 0 ? (i == 0 ? .5f : i == 1 ? .25f : .75f) : .22f + .14f * (i % 5);
                spawns[i] = new TutorialSequence.Spawn
                {
                    monster = isBoss ? boss : wave == 3 && i >= 6 ? fast : basic,
                    atSeconds = wave == 0 ? 0 : i * (wave == 1 ? 3f : wave == 2 ? 2.5f : wave == 3 ? 2f : 1.2f),
                    viewport = new Vector2(isBoss ? .5f : x, wave == 0 ? .72f : .86f),
                    health = isBoss ? 300 : 20 + wave * 5,
                    speed = wave == 0 ? .1f : wave == 3 && i >= 6 ? .8f : .25f,
                    attack = isBoss ? 3 : 2, experience = exp,
                    targetSide = wave == 0 ? (i == 1 ? -1 : i == 2 ? 1 : 0) : 0,
                    waitForPreviousDefeated = isBoss
                };
            }
            value.waves[wave] = new TutorialSequence.Wave { stepId = "wave." + (wave + 1), spawns = spawns };
        }
        value.Validate(); AssetDatabase.CreateAsset(value, SequencePath); AssetDatabase.SaveAssetIfDirty(value);
        return value;
    }
    [MenuItem("Tools/ProjectS/Tutorial/Validate Main Tutorial")]
    public static void Validate() { One<MainTutorialHost>(Main()).Validate(); }
}
#endif
