using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Starts a real, isolated DEV guest session from the authored startup scene.</summary>
[InitializeOnLoad]
public sealed class ProjectSFirstLaunchTestWindow : EditorWindow
{
    const string RestoreKey = "ProjectS.EditorFirstLaunch.RestoreStartScene";
    const string PreviousSceneKey = "ProjectS.EditorFirstLaunch.PreviousStartScene";
    const string StartupPath = "Assets/Scenes/BackendStartup.unity";

    static ProjectSFirstLaunchTestWindow() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

    [MenuItem("Tools/ProjectS/Testing/First Launch (DEV)")]
    public static void Open() => GetWindow<ProjectSFirstLaunchTestWindow>("First Launch DEV");

    void OnGUI()
    {
        EditorGUILayout.LabelField("최초 실행 테스트 (DEV)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("버튼을 누를 때마다 DEV 서버의 새 게스트 계정으로 약관부터 시작합니다. 기존 에디터 게스트 인증과 약관 동의는 사용하지 않습니다. 테스트 계정은 DEV 서버에 생성됩니다.", MessageType.Info);
        EditorGUILayout.HelpBox("Play를 종료하면 원래 에디터 실행 씬과 기존 인증 상태로 돌아갑니다. 네트워크와 DEV 서버의 튜토리얼 설정이 필요합니다.", MessageType.None);
        if (EditorFirstLaunchTest.Active)
            EditorGUILayout.HelpBox("최초 실행 테스트가 진행 중입니다. 종료하려면 Play를 중지하세요.", MessageType.Warning);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorFirstLaunchTest.Active))
            if (GUILayout.Button("새 게스트로 최초 실행 시작", GUILayout.Height(32)))
                StartTest();
    }

    public static void StartTest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorFirstLaunchTest.Active)
            throw new InvalidOperationException("Stop Play Mode before starting a new first-launch test.");
        var settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null || settings.Environment != "dev" || !settings.IsConfigured
            || !settings.RequiresSuccessfulHandshakeForCurrentBuild)
        {
            EditorUtility.DisplayDialog("DEV 최초 실행 테스트", "DEV 서버 연결과 필수 로그인 설정을 확인해 주세요.", "확인");
            return;
        }
        var startup = AssetDatabase.LoadAssetAtPath<SceneAsset>(StartupPath);
        if (startup == null) throw new InvalidOperationException("The BackendStartup scene is missing.");
        SessionState.SetString(PreviousSceneKey, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetBool(RestoreKey, true);
        try
        {
            EditorFirstLaunchTest.Begin();
            EditorSceneManager.playModeStartScene = startup;
            EditorApplication.EnterPlaymode();
        }
        catch
        {
            Restore();
            throw;
        }
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(RestoreKey, false))
            Restore();
    }

    static void Restore()
    {
        EditorFirstLaunchTest.End();
        string previous = SessionState.GetString(PreviousSceneKey, "");
        EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
            ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
        SessionState.EraseString(PreviousSceneKey);
        SessionState.EraseBool(RestoreKey);
    }
}
