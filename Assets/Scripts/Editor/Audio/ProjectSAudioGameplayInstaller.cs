using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectS.Audio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Explicit authoring migration. Never scans or adds components during gameplay.</summary>
public static class ProjectSAudioGameplayInstaller
{
    static readonly string[] OwnedRoots = { "Assets/Prefabs", "Assets/Resources", "Assets/Scripts" };
    static readonly List<string> report = new();

    // Batch entry point is used in an isolated project so an open, unsaved scene is never saved.
    public static void InstallInBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use an isolated batch project for the scene migration.");
        report.Clear();
        InstallApprovedCatalog();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", OwnedRoots))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            try { if (Connect(root, path)) PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (string path in new[] { "Assets/Scenes/Main.unity", "Assets/Scenes/BackendStartup.unity" })
        {
            if (!File.Exists(path)) continue;
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            bool changed = false;
            foreach (var root in scene.GetRootGameObjects()) changed |= Connect(root, path);
            if (changed) EditorSceneManager.SaveScene(scene);
        }
        ProjectSAudioValidation.ValidateOrThrow();
        Directory.CreateDirectory("Logs/Audio");
        File.WriteAllLines("Logs/Audio/gameplay-bindings.tsv", report);
        Debug.Log("[ProjectS Audio] Approved catalog and authored UI bindings installed: " + report.Count);
    }

    [MenuItem("Tools/ProjectS/Audio/Add Missing Feedback to Selected UI")]
    public static void ConnectSelection()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        foreach (var root in Selection.gameObjects) Connect(root, "Selection", true);
    }

    static bool Connect(GameObject root, string asset, bool undo = false)
    {
        bool changed = false;
        foreach (var button in root.GetComponentsInChildren<Button>(true))
        {
            if (button.GetComponent<UiSoundEmitter>() != null) continue;
            var emitter = undo ? Undo.AddComponent<UiSoundEmitter>(button.gameObject) : button.gameObject.AddComponent<UiSoundEmitter>();
            var serialized = new SerializedObject(emitter);
            SoundId id = Classify(button);
            serialized.FindProperty("sound").intValue = (int)id;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            report.Add(asset + "\t" + Hierarchy(button.transform) + "\t" + id);
            changed = true;
        }
        foreach (var toggle in root.GetComponentsInChildren<Toggle>(true))
        {
            if (toggle.GetComponent<UiToggleSoundEmitter>() == null)
            {
                if (undo) Undo.AddComponent<UiToggleSoundEmitter>(toggle.gameObject); else toggle.gameObject.AddComponent<UiToggleSoundEmitter>();
                report.Add(asset + "\t" + Hierarchy(toggle.transform) + "\tUiToggle"); changed = true;
            }
        }
        foreach (var settings in root.GetComponentsInChildren<SettingUI>(true))
        {
            foreach (var control in settings.GetComponentsInChildren<Selectable>(true))
                report.Add("SETTINGS\t" + Hierarchy(control.transform) + "\t" + control.GetType().Name);
            var music = FindSettingControl<Slider>(settings.transform, "Music");
            var sfx = FindSettingControl<Slider>(settings.transform, "SFX");
            if (music == null || sfx == null || settings.GetComponent<AudioSettingsBinder>() != null) continue;
            var binder = undo ? Undo.AddComponent<AudioSettingsBinder>(settings.gameObject) : settings.gameObject.AddComponent<AudioSettingsBinder>();
            var serialized = new SerializedObject(binder);
            serialized.FindProperty("musicVolume").objectReferenceValue = music;
            serialized.FindProperty("sfxVolume").objectReferenceValue = sfx;
            serialized.ApplyModifiedPropertiesWithoutUndo(); changed = true;
            foreach (var slider in new[] { music, sfx })
                if (slider.GetComponent<UiSliderSoundEmitter>() == null)
                {
                    if (undo) Undo.AddComponent<UiSliderSoundEmitter>(slider.gameObject); else slider.gameObject.AddComponent<UiSliderSoundEmitter>();
                    report.Add(asset + "\t" + Hierarchy(slider.transform) + "\tUiToggle");
                }
        }
        return changed;
    }

    static T FindSettingControl<T>(Transform root, string owner) where T : Selectable
    {
        // Names identify the authored setting rows, not text or font roles.
        foreach (var control in root.GetComponentsInChildren<T>(true))
            for (var parent = control.transform; parent != null && parent != root; parent = parent.parent)
                if (parent.name == owner) return control;
        return null;
    }

    public static SoundId Classify(Button button)
    {
        if (button.GetComponent<LanguageList_Button>() != null) return SoundId.UiTab;
        SoundId result = SoundId.UiConfirm;
        var serialized = new SerializedObject(button);
        var calls = serialized.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
        {
            string method = button.onClick.GetPersistentMethodName(i);
            var target = button.onClick.GetPersistentTarget(i);
            if (target is BottomFlushMenuControl && method == "FocusIcon") return SoundId.UiTab;
            if (method.StartsWith("Close", StringComparison.Ordinal) || method.StartsWith("Cancel", StringComparison.Ordinal)
                || method == "ReturnToLobby") return SoundId.UiPopupClose;
            if (method.StartsWith("Open", StringComparison.Ordinal) || method.StartsWith("ShowDetail", StringComparison.Ordinal))
                result = SoundId.UiPopupOpen;
            if (method == "SetActive" && target is GameObject panel && calls != null)
            {
                var call = calls.GetArrayElementAtIndex(i);
                bool active = call.FindPropertyRelative("m_Arguments.m_BoolArgument").boolValue;
                if (!active && button.transform.IsChildOf(panel.transform)) return SoundId.UiPopupClose;
                if (active) result = SoundId.UiPopupOpen;
            }
        }
        return result;
    }

    static string Hierarchy(Transform target)
    {
        string value = target.name;
        while ((target = target.parent) != null) value = target.name + "/" + value;
        return value;
    }

    public static void InstallApprovedCatalog()
    {
        ProjectSAudioInstaller.Install();
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>(ProjectSAudioInstaller.CommonPath);
        var cues = bank.cues.ToList();
        Add(SoundId.RewardClaim, "Reward claim", "positive_feedback_and_success/currency_gained.wav");
        Add(SoundId.ItemAcquired, "Item acquired", "positive_feedback_and_success/item_acquired_01.wav");
        Add(SoundId.RewardCrateOpen, "Reward crate open", "miscellaneous_and_unique_ui/reward_crate_open_01.wav");
        Add(SoundId.PurchaseSuccess, "Purchase success", "shop_and_economy/purchase_success_01.wav");
        Add(SoundId.UpgradeSuccess, "Upgrade success", "crafting_and_upgrading/upgrade_applied_01.wav");
        bank.cues = cues.ToArray(); bank.loadOnStartup = true;
        bank.notes = "UiBack and UiPopupClose use their catalog settings. Replace clips and adjust Intentionally Silent without changing gameplay callers.";
        EditorUtility.SetDirty(bank); AssetDatabase.SaveAssetIfDirty(bank);
        var root = PrefabUtility.LoadPrefabContents(ProjectSAudioInstaller.RootPath);
        try
        {
            if (root.GetComponent<UiAudioFeedbackFlush>() == null)
            { root.AddComponent<UiAudioFeedbackFlush>(); PrefabUtility.SaveAsPrefabAsset(root, ProjectSAudioInstaller.RootPath); }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        void Add(SoundId id, string label, string relative)
        {
            if (cues.Any(cue => cue.id == id)) return; // Re-running preserves subsequent editor replacements.
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sounds/CompleteUISFX/" + relative);
            if (clip == null) throw new FileNotFoundException(relative);
            ProjectSAudioInstaller.ApplyShortSfxPreset(clip);
            cues.Add(new SoundCueDefinition { id = id, displayName = label, clips = new[] { clip },
                gain = .4f, pitchMin = 1, pitchMax = 1, maxConcurrent = 1, cooldownSeconds = .12f });
        }
    }
}
