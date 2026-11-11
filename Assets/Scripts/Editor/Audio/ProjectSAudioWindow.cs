using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using ProjectS.Audio;
using UnityEditor;
using UnityEngine;

public sealed class ProjectSAudioWindow : EditorWindow
{
    sealed class LibraryItem { public string Path, Name; }
    readonly List<LibraryItem> library = new();
    readonly List<LibraryItem> filtered = new();
    readonly List<string> usage = new();
    readonly Dictionary<SoundBankSO, AudioBankLease> previewLeases = new();
    SoundBankSO bank;
    AudioRuntimeConfigSO config;
    SerializedObject serializedBank;
    int tab, selected = -1, page;
    string catalogQuery = "", libraryQuery = "";
    Vector2 listScroll, detailScroll, libraryScroll, runtimeScroll;
    AudioClip libraryClip;
    string libraryPath;
    double nextRuntimeRepaint;
    bool libraryDirty = true;
    SoundId newId = SoundId.HitSmall;
    List<string> validation;

    [MenuItem("Tools/ProjectS/Audio/Open Manager", priority = 0)]
    public static void Open() => GetWindow<ProjectSAudioWindow>("ProjectS Audio");
    void OnEnable()
    {
        minSize = new Vector2(840, 520);
        config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>(ProjectSAudioInstaller.ConfigPath);
        SetBank(AssetDatabase.LoadAssetAtPath<SoundBankSO>(ProjectSAudioInstaller.CommonPath));
        EditorApplication.projectChanged += ProjectChanged;
        EditorApplication.playModeStateChanged += PlayStateChanged;
        EditorApplication.update += EditorTick;
    }
    void OnDisable()
    {
        EditorApplication.projectChanged -= ProjectChanged;
        EditorApplication.playModeStateChanged -= PlayStateChanged;
        EditorApplication.update -= EditorTick;
        StopPreview(); ReleasePreviewLeases();
    }
    void ProjectChanged() { libraryDirty = true; Repaint(); }
    void PlayStateChanged(PlayModeStateChange state) { StopPreview(); ReleasePreviewLeases(); Repaint(); }
    void EditorTick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < nextRuntimeRepaint) return;
        nextRuntimeRepaint = EditorApplication.timeSinceStartup + .25; Repaint();
    }
    void SetBank(SoundBankSO value)
    { bank = value; serializedBank = bank != null ? new SerializedObject(bank) : null; selected = bank != null && bank.cues.Length > 0 ? 0 : -1; validation = null; usage.Clear(); }

    void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.Label("ProjectS Audio", EditorStyles.boldLabel, GUILayout.Width(115));
            tab = GUILayout.Toolbar(tab, new[] { "카탈로그", "음원 라이브러리", "런타임" }, EditorStyles.toolbarButton);
            if (GUILayout.Button("검증", EditorStyles.toolbarButton, GUILayout.Width(55))) validation = ProjectSAudioValidation.Inspect(config);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("누락 에셋 생성", EditorStyles.toolbarButton, GUILayout.Width(110)))
                {
                    ProjectSAudioInstaller.Install();
                    config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>(ProjectSAudioInstaller.ConfigPath);
                    if (bank == null) SetBank(AssetDatabase.LoadAssetAtPath<SoundBankSO>(ProjectSAudioInstaller.CommonPath));
                }
        }
        if (config == null) { EditorGUILayout.HelpBox("누락 에셋 생성으로 공통 뱅크·믹서·16개 재생 슬롯을 준비하세요.", MessageType.Info); return; }
        using (new EditorGUILayout.HorizontalScope())
        {
            var next = EditorGUILayout.ObjectField("사운드 뱅크", bank, typeof(SoundBankSO), false) as SoundBankSO;
            if (next != bank) SetBank(next);
            if (GUILayout.Button("설정 선택", GUILayout.Width(85))) Selection.activeObject = config;
            if (GUILayout.Button("믹서", GUILayout.Width(55))) { Selection.activeObject = config.mixer; AssetDatabase.OpenAsset(config.mixer); }
        }
        if (validation != null)
        {
            if (validation.Count == 0) EditorGUILayout.HelpBox("카탈로그 검증 통과", MessageType.Info);
            else EditorGUILayout.HelpBox(string.Join("\n", validation), MessageType.Error);
        }
        if (tab == 0) DrawCatalog(); else if (tab == 1) DrawLibrary(); else DrawRuntime();
    }
    bool Matches(SoundCueDefinition cue) => cue != null && (string.IsNullOrEmpty(catalogQuery)
        || cue.id.ToString().IndexOf(catalogQuery, StringComparison.OrdinalIgnoreCase) >= 0
        || (cue.displayName ?? "").IndexOf(catalogQuery, StringComparison.OrdinalIgnoreCase) >= 0
        || cue.group.ToString().IndexOf(catalogQuery, StringComparison.OrdinalIgnoreCase) >= 0);
    void DrawCatalog()
    {
        if (bank == null) return;
        catalogQuery = EditorGUILayout.TextField("ID · 이름 · 그룹 검색", catalogQuery);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(230)))
            {
                listScroll = EditorGUILayout.BeginScrollView(listScroll);
                for (int i = 0; i < bank.cues.Length; i++)
                {
                    var cue = bank.cues[i]; if (!Matches(cue)) continue;
                    string label = cue.id + "  [" + cue.group + "]";
                    if (GUILayout.Toggle(selected == i, label, "Button")) { if (selected != i) usage.Clear(); selected = i; }
                }
                EditorGUILayout.EndScrollView();
                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                {
                    newId = (SoundId)EditorGUILayout.EnumPopup(newId);
                    if (GUILayout.Button("이 ID 항목 추가")) AddCue();
                }
            }
            using (new EditorGUILayout.VerticalScope())
            {
                detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
                if (selected >= 0 && selected < bank.cues.Length)
                {
                    var cue = bank.cues[selected];
                    EditorGUILayout.LabelField(cue.id.ToString(), EditorStyles.boldLabel);
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                    {
                        serializedBank.Update();
                        EditorGUILayout.PropertyField(serializedBank.FindProperty("loadOnStartup"));
                        EditorGUILayout.PropertyField(serializedBank.FindProperty("activeContexts"));
                        var entry = serializedBank.FindProperty("cues").GetArrayElementAtIndex(selected);
                        entry.isExpanded = true; EditorGUILayout.PropertyField(entry, true);
                        if (serializedBank.ApplyModifiedProperties()) { validation = null; libraryDirty = true; }
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("원본 첫 클립 청음")) Preview(cue.clips != null && cue.clips.Length > 0 ? cue.clips[0] : null);
                        if (GUILayout.Button("청음 정지")) StopPreview();
                    }
                    if (EditorApplication.isPlaying) DrawLiveCue(cue);
                    else EditorGUILayout.HelpBox("클립은 드래그로 교체할 수 있습니다. Play 중에는 원본 편집이 잠기며 런타임 게인만 임시 조절합니다.", MessageType.None);
                    if (GUILayout.Button("코드 참조 · 에셋 의존성 찾기")) FindUsage(cue);
                    foreach (string path in usage) if (GUILayout.Button(path, EditorStyles.linkLabel)) AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(path));
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                    {
                        if (GUILayout.Button("이 뱅크 저장")) AssetDatabase.SaveAssetIfDirty(bank);
                        if (GUILayout.Button("선택 항목 제거"))
                        {
                            Undo.RecordObject(bank, "Remove sound cue");
                            var entries = new List<SoundCueDefinition>(bank.cues); entries.RemoveAt(selected); bank.cues = entries.ToArray();
                            EditorUtility.SetDirty(bank); selected = Math.Min(selected, bank.cues.Length - 1); serializedBank.Update();
                        }
                    }
                }
                else EditorGUILayout.HelpBox("사용할 사운드 ID를 추가하고 라이브러리에서 클립을 배정하세요.", MessageType.Info);
                EditorGUILayout.EndScrollView();
            }
        }
    }
    void AddCue()
    {
        if (!AudioLimits.Valid(newId) || !Enum.IsDefined(typeof(SoundId), newId)) return;
        foreach (var registered in config.banks)
            if (registered != null) foreach (var cue in registered.cues)
                if (cue.id == newId) { ShowNotification(new GUIContent("이미 등록된 ID입니다")); return; }
        Undo.RecordObject(bank, "Add sound cue");
        var entries = new List<SoundCueDefinition>(bank.cues);
        bool combat = (int)newId >= 40, music = newId == SoundId.LobbyMusic || newId == SoundId.CombatMusic || newId == SoundId.BossMusic;
        bool important = newId == SoundId.BossWarning || newId == SoundId.BoxDanger || newId == SoundId.StageClear || newId == SoundId.StageDefeat || newId == SoundId.PlayerLevelUp;
        entries.Add(new SoundCueDefinition { id = newId, displayName = newId.ToString(), group = combat ? SoundGroup.Combat : music ? SoundGroup.Music : important ? SoundGroup.Important : SoundGroup.UI,
            allowedContexts = combat ? AudioContext.Playing : AudioContext.All, priority = combat ? 160 : music ? 48 : important ? 24 : 64,
            loop = music || newId == SoundId.SkillLoop });
        bank.cues = entries.ToArray(); selected = entries.Count - 1; EditorUtility.SetDirty(bank); serializedBank.Update();
    }
    void DrawLiveCue(SoundCueDefinition cue)
    {
        var service = GameAudioService.Instance;
        if (service == null || !service.IsInitialized) return;
        EditorGUILayout.HelpBox("카탈로그는 Play 진입 시 복사됩니다. 클립·정책 교체는 Play 종료 후 적용하세요. 원본 청음은 게임의 재생 제한을 우회합니다.", MessageType.Info);
        float before = service.RuntimeGain(cue.id);
        float gain = EditorGUILayout.Slider("런타임 게인", before, 0, 1);
        if (gain != before) service.SetRuntimeGain(cue.id, gain);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("게임 정책으로 재생"))
            {
                bool acquired = false;
                for (int i = 0; i < service.BankCount; i++) if (service.GetBank(i) == bank) { acquired = true; break; }
                if (acquired)
                {
                    if (!previewLeases.ContainsKey(bank)) previewLeases.Add(bank, service.AcquireBank(bank));
                    if (!service.TryPlay(cue.id)) ShowNotification(new GUIContent("현재 상태·로딩·재생 제한으로 생략되었습니다"));
                }
                else ShowNotification(new GUIContent("현재 런타임에 없는 뱅크입니다"));
            }
            if (GUILayout.Button("임시 게인을 에셋에 저장"))
            { Undo.RecordObject(bank, "Save runtime sound gain"); cue.gain = service.RuntimeGain(cue.id); EditorUtility.SetDirty(bank); AssetDatabase.SaveAssetIfDirty(bank); }
        }
        var stats = service.Statistics(cue.id);
        EditorGUILayout.LabelField($"요청 {stats.Requests}   재생 {stats.Plays}   병합 {stats.Coalesced}   생략 {stats.Drops}");
    }
    void ScanLibrary()
    {
        library.Clear();
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Sounds" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            library.Add(new LibraryItem { Path = path, Name = Path.GetFileNameWithoutExtension(path) });
        }
        library.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path)); libraryDirty = false; FilterLibrary();
    }
    void FilterLibrary()
    {
        filtered.Clear(); page = 0;
        foreach (var item in library) if (string.IsNullOrEmpty(libraryQuery) || item.Path.IndexOf(libraryQuery, StringComparison.OrdinalIgnoreCase) >= 0) filtered.Add(item);
    }
    void DrawLibrary()
    {
        if (libraryDirty) ScanLibrary();
        using (new EditorGUILayout.HorizontalScope())
        {
            string next = EditorGUILayout.TextField("경로 · 파일명 검색", libraryQuery);
            if (next != libraryQuery) { libraryQuery = next; FilterLibrary(); }
            if (GUILayout.Button("새로고침", GUILayout.Width(90))) ScanLibrary();
        }
        EditorGUILayout.LabelField($"원본 {library.Count}개 / 검색 {filtered.Count}개 · 런타임에는 선정한 클립만 포함됩니다.");
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(position.width * .48f)))
            {
                libraryScroll = EditorGUILayout.BeginScrollView(libraryScroll);
                int start = page * 50, end = Math.Min(start + 50, filtered.Count);
                for (int i = start; i < end; i++)
                {
                    var item = filtered[i];
                    if (GUILayout.Toggle(libraryPath == item.Path, new GUIContent(item.Name, item.Path), "Button"))
                    { if (libraryPath != item.Path) { libraryPath = item.Path; libraryClip = AssetDatabase.LoadAssetAtPath<AudioClip>(item.Path); } }
                }
                EditorGUILayout.EndScrollView();
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(page == 0)) if (GUILayout.Button("이전")) page--;
                    GUILayout.Label((page + 1) + " / " + Math.Max(1, (filtered.Count + 49) / 50));
                    using (new EditorGUI.DisabledScope((page + 1) * 50 >= filtered.Count)) if (GUILayout.Button("다음")) page++;
                }
            }
            using (new EditorGUILayout.VerticalScope())
            {
                if (libraryClip == null) { EditorGUILayout.HelpBox("음원을 선택하면 원본 청음과 카탈로그 교체를 할 수 있습니다.", MessageType.Info); return; }
                EditorGUILayout.ObjectField(libraryClip, typeof(AudioClip), false);
                EditorGUILayout.LabelField(libraryPath, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField($"{libraryClip.length:F3}초 · {libraryClip.frequency}Hz · {libraryClip.channels}ch");
                var importer = AssetImporter.GetAtPath(libraryPath) as AudioImporter;
                if (importer != null)
                    EditorGUILayout.LabelField($"{importer.defaultSampleSettings.loadType} / {importer.defaultSampleSettings.compressionFormat}\nBackground {importer.loadInBackground} / Preload {importer.defaultSampleSettings.preloadAudioData}", EditorStyles.wordWrappedLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("원본 청음")) Preview(libraryClip);
                    if (GUILayout.Button("정지")) StopPreview();
                    if (GUILayout.Button("원본 선택")) Selection.activeObject = libraryClip;
                }
                EditorGUILayout.Space();
                if (bank != null && selected >= 0 && selected < bank.cues.Length)
                {
                    var cue = bank.cues[selected];
                    EditorGUILayout.LabelField("교체 대상", bank.name + " / " + cue.id);
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                    {
                        if (GUILayout.Button("선택 항목의 첫 클립 교체"))
                        {
                            Undo.RecordObject(bank, "Replace selected sound clip");
                            if (cue.clips == null || cue.clips.Length == 0) cue.clips = new[] { libraryClip }; else cue.clips[0] = libraryClip;
                            EditorUtility.SetDirty(bank); serializedBank.Update(); validation = null;
                        }
                        if (GUILayout.Button("선택한 원본에 짧은 SFX 임포트 적용")) ProjectSAudioInstaller.ApplyShortSfxPreset(libraryClip);
                    }
                }
                EditorGUILayout.Space(); EditorGUILayout.LabelField("이 클립을 사용하는 카탈로그 항목", EditorStyles.boldLabel);
                foreach (var registered in config.banks)
                    if (registered != null) foreach (var cue in registered.cues)
                        if (cue.clips != null && Array.IndexOf(cue.clips, libraryClip) >= 0)
                            if (GUILayout.Button(registered.name + " / " + cue.id)) { SetBank(registered); selected = Array.IndexOf(registered.cues, cue); tab = 0; }
            }
        }
    }
    void DrawRuntime()
    {
        var service = GameAudioService.Instance;
        if (!EditorApplication.isPlaying || service == null || !service.IsInitialized)
        { EditorGUILayout.HelpBox("Play 중 상태·슬롯·생략 사유를 표시합니다. 원본 데이터에 자동 저장하지 않습니다.", MessageType.Info); return; }
        runtimeScroll = EditorGUILayout.BeginScrollView(runtimeScroll);
        EditorGUILayout.LabelField($"{service.Context} · 중단 {service.IsSuspended} · 슬롯 {service.ActiveVoiceCount}/{AudioLimits.VoiceCount}", EditorStyles.boldLabel);
        for (int i = 0; i < AudioLimits.VoiceCount; i++)
        {
            var voice = service.VoiceInfo(i);
            EditorGUILayout.LabelField($"{i:00}  {voice.Group}", !voice.Active ? "—" : $"{voice.Id} · {voice.Clip?.name} · {voice.Volume:F2}{(voice.Paused ? " · PAUSED" : "")}");
        }
        for (int i = 0; i < service.BankCount; i++) EditorGUILayout.LabelField(service.GetBank(i).name, $"사용권 {service.BankReferences(i)} / 준비 {service.IsBankReady(i)}");
        for (int i = 0; i < (int)AudioDropReason.Count; i++) EditorGUILayout.LabelField(((AudioDropReason)i).ToString(), service.DropCount((AudioDropReason)i).ToString());
        if (GUILayout.Button("모든 소리 정지")) service.StopAll();
        EditorGUILayout.EndScrollView();
    }
    void FindUsage(SoundCueDefinition cue)
    {
        usage.Clear(); string token = "SoundId." + cue.id;
        foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/Scripts" }))
        { string path = AssetDatabase.GUIDToAssetPath(guid); if (File.ReadAllText(path).Contains(token)) usage.Add(path); }
        if (cue.clips != null)
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab t:Scene", new[] { "Assets/Prefabs", "Assets/Scenes", "Assets/Resources/Audio" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid); var dependencies = AssetDatabase.GetDependencies(path, true);
                foreach (var clip in cue.clips)
                    if (clip != null && Array.IndexOf(dependencies, AssetDatabase.GetAssetPath(clip)) >= 0) { usage.Add(path); break; }
            }
        string emitterGuid = AssetDatabase.AssetPathToGUID("Assets/Scripts/Audio/Integration/UiSoundEmitter.cs");
        if (!string.IsNullOrEmpty(emitterGuid))
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab t:Scene", new[] { "Assets/Prefabs", "Assets/Scenes" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid), text = File.ReadAllText(path);
                if (!text.Contains(emitterGuid)) continue;
                foreach (string block in text.Split(new[] { "--- !u!" }, StringSplitOptions.None))
                    if (block.Contains("guid: " + emitterGuid) && Regex.IsMatch(block, @"(?m)^\s+sound: " + (int)cue.id + @"\s*$"))
                    { if (!usage.Contains(path)) usage.Add(path); break; }
            }
        if (usage.Count == 0) ShowNotification(new GUIContent("직접 코드 참조나 클립 의존성을 찾지 못했습니다"));
    }
    static Type AudioUtil => typeof(Editor).Assembly.GetType("UnityEditor.AudioUtil");
    public static void Preview(AudioClip clip)
    {
        StopPreview(); if (clip == null) return;
        var method = AudioUtil?.GetMethod("PlayPreviewClip", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
        if (method == null) throw new NotSupportedException("Unity editor audio preview is unavailable in this version.");
        method.Invoke(null, new object[] { clip, 0, false });
    }
    public static void StopPreview() => AudioUtil?.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, null);
    void ReleasePreviewLeases() { foreach (var lease in previewLeases.Values) lease.Dispose(); previewLeases.Clear(); }
}
