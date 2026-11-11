using System;
using System.IO;
using System.Reflection;
using ProjectS.Audio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;

public static class ProjectSAudioInstaller
{
    public const string ConfigPath = "Assets/Audio/Catalogs/AudioRuntimeConfig.asset";
    public const string CommonPath = "Assets/Audio/Catalogs/Common.asset";
    public const string CombatPath = "Assets/Audio/Catalogs/Combat.asset";
    public const string MixerPath = "Assets/Audio/Mixers/ProjectS.mixer";
    public const string RootPath = "Assets/Resources/Audio/GameAudioRoot.prefab";
    const string UiRoot = "Assets/Sounds/CompleteUISFX/";

    [MenuItem("Tools/ProjectS/Audio/Create Missing Assets")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Install audio assets outside Play Mode.");
        Folder("Assets/Audio/Catalogs"); Folder("Assets/Audio/Mixers"); Folder("Assets/Resources/Audio");
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        if (mixer == null || AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>(ConfigPath) == null) mixer = CreateMixer();
        var common = AssetDatabase.LoadAssetAtPath<SoundBankSO>(CommonPath);
        if (common == null)
        {
            common = ScriptableObject.CreateInstance<SoundBankSO>(); common.loadOnStartup = true;
            common.notes = "Initial UI candidates. Audition and replace in Tools > ProjectS > Audio. Full gameplay bindings are a separate step.";
            common.cues = new[] {
                Cue(SoundId.UiConfirm, "Confirm", "basic_interactions_and_navigation/button_click_03.wav"),
                Cue(SoundId.UiBack, "Back", "basic_interactions_and_navigation/menu_close_01.wav"),
                Cue(SoundId.UiTab, "Tab", "basic_interactions_and_navigation/navigation_01.wav"),
                Cue(SoundId.UiPopupOpen, "Popup open", "basic_interactions_and_navigation/menu_open_fast_01.wav"),
                Cue(SoundId.UiPopupClose, "Popup close", "basic_interactions_and_navigation/menu_close_01.wav"),
                Cue(SoundId.UiToggle, "Toggle", "basic_interactions_and_navigation/toggle_switch_02.wav"),
                Cue(SoundId.UiDenied, "Denied", "negative_feedback_and_warnings/access_denied_01.wav"),
                Cue(SoundId.PlayerLevelUp, "Player level up", "positive_feedback_and_success/level_up_01.wav")
            };
            // menu_close_01 is temporarily muted until the user chooses a replacement.
            common.cues[1].intentionallySilent = true;
            common.cues[4].intentionallySilent = true;
            common.cues[6].family = SoundFamily.Rejection; common.cues[6].cooldownSeconds = .3f; common.cues[6].maxConcurrent = 1;
            common.cues[7].group = SoundGroup.Important; common.cues[7].priority = 32; common.cues[7].maxConcurrent = 1;
            AssetDatabase.CreateAsset(common, CommonPath);
        }
        var combat = AssetDatabase.LoadAssetAtPath<SoundBankSO>(CombatPath);
        if (combat == null)
        {
            combat = ScriptableObject.CreateInstance<SoundBankSO>();
            combat.notes = "Assign auditioned combat clips here. Loaded during entry/combat; original library remains editor-only.";
            AssetDatabase.CreateAsset(combat, CombatPath);
        }
        var config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>(ConfigPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<AudioRuntimeConfigSO>();
            config.banks = new[] { common, combat }; config.mixer = mixer;
            config.musicOutput = Group(mixer, "MusicState"); config.uiOutput = Group(mixer, "UI");
            config.importantOutput = Group(mixer, "Important"); config.combatOutput = Group(mixer, "CombatState");
            AssetDatabase.CreateAsset(config, ConfigPath);
        }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(RootPath) == null)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("GameAudioRoot");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                root.SetActive(false);
                var service = root.AddComponent<GameAudioService>(); root.AddComponent<AudioStateBridge>();
                var serialized = new SerializedObject(service);
                serialized.FindProperty("configuration").objectReferenceValue = config;
                var sources = serialized.FindProperty("sources"); sources.arraySize = AudioLimits.VoiceCount;
                for (int index = 0; index < AudioLimits.VoiceCount; index++)
                {
                    var child = new GameObject("Voice " + index.ToString("00")); child.transform.SetParent(root.transform, false);
                    var source = child.AddComponent<AudioSource>(); source.playOnAwake = false; source.spatialBlend = 0;
                    SoundGroup group = index < 2 ? SoundGroup.Music : index < 6 ? SoundGroup.UI : index < 8 ? SoundGroup.Important : SoundGroup.Combat;
                    source.outputAudioMixerGroup = config.Output(group);
                    sources.GetArrayElementAtIndex(index).objectReferenceValue = source;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo(); root.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(root, RootPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene); }
        }
        var authoredRoot = PrefabUtility.LoadPrefabContents(RootPath);
        try
        {
            // RequireComponent can add a transient missing dependency while loading an older prefab.
            bool serializedFlush = File.ReadAllText(RootPath).Contains(AssetDatabase.AssetPathToGUID("Assets/Scripts/Audio/Runtime/UiAudioFeedbackFlush.cs"));
            if (!serializedFlush)
            {
                if (authoredRoot.GetComponent<UiAudioFeedbackFlush>() == null) authoredRoot.AddComponent<UiAudioFeedbackFlush>();
                PrefabUtility.SaveAsPrefabAsset(authoredRoot, RootPath);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(authoredRoot); }
        AssetDatabase.SaveAssetIfDirty(common); AssetDatabase.SaveAssetIfDirty(combat);
        AssetDatabase.SaveAssetIfDirty(config); AssetDatabase.SaveAssetIfDirty(mixer);
        ProjectSAudioValidation.ValidateOrThrow();
        Debug.Log("[ProjectS Audio] Assets ready. Existing catalogs, mixer, prefab customizations and gameplay scenes retained.");
    }
    static SoundCueDefinition Cue(SoundId id, string label, string relative)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(UiRoot + relative);
        if (clip == null) throw new FileNotFoundException("Missing sound candidate", UiRoot + relative);
        ApplyShortSfxPreset(clip);
        return new SoundCueDefinition { id = id, displayName = label, clips = new[] { clip } };
    }
    public static void ApplyShortSfxPreset(AudioClip clip)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Change import settings outside Play Mode.");
        var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
        if (importer == null) return;
        Undo.RecordObject(importer, "Apply selected SFX import settings");
        var settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        settings.compressionFormat = clip.length > 1 ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.PCM;
        settings.preloadAudioData = false;
        importer.defaultSampleSettings = settings;
        importer.loadInBackground = true;
        // Preserve source channels, sample rate, platform overrides and GUID.
        importer.SaveAndReimport();
    }
    static AudioMixerGroup Group(AudioMixer mixer, string name)
    {
        foreach (var group in mixer.FindMatchingGroups(string.Empty)) if (group.name == name) return group;
        throw new InvalidOperationException("Mixer group is missing: " + name);
    }
    static AudioMixer CreateMixer()
    {
        // Unity has no public mixer authoring API. Keep the version-specific adapter in editor code only.
        var type = typeof(Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController", true);
        var create = type.GetMethod("CreateMixerControllerAtPath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (create == null) throw new NotSupportedException("This Unity version does not expose mixer creation.");
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        if (mixer == null) { create.Invoke(null, new object[] { MixerPath }); mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath); }
        if (mixer == null) throw new InvalidOperationException("Unity did not create the audio mixer.");
        var master = type.GetProperty("masterGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(mixer) as AudioMixerGroup;
        if (master == null) throw new InvalidOperationException("Mixer master group was not created.");
        var createGroup = type.GetMethod("CreateNewGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(string), typeof(bool) }, null);
        if (createGroup == null) throw new NotSupportedException("This Unity version does not expose group creation.");
        AudioMixerGroup Add(string name, AudioMixerGroup parent)
        {
            foreach (var existing in mixer.FindMatchingGroups(string.Empty)) if (existing.name == name) return existing;
            var group = createGroup.Invoke(mixer, new object[] { name, true }) as AudioMixerGroup;
            if (group == null) throw new InvalidOperationException("Group creation failed: " + name);
            if (!AssetDatabase.Contains(group)) AssetDatabase.AddObjectToAsset(group, mixer);
            var serialized = new SerializedObject(parent); var children = serialized.FindProperty("m_Children");
            children.InsertArrayElementAtIndex(children.arraySize); children.GetArrayElementAtIndex(children.arraySize - 1).objectReferenceValue = group;
            serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(group); return group;
        }
        Add("MusicState", Add("MusicUser", master));
        var sfx = Add("SfxUser", master);
        Add("UI", sfx); Add("CombatState", sfx); Add("Important", sfx);
        EditorUtility.SetDirty(mixer); AssetDatabase.SaveAssetIfDirty(mixer);
        return mixer;
    }
    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        Folder(Path.GetDirectoryName(path).Replace('\\', '/'));
        AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
    }
}
