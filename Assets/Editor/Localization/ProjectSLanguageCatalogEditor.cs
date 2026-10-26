using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization;

/// <summary>Edits Locale GUIDs through asset pickers while keeping Resources free of direct Locale dependencies.</summary>
[CustomEditor(typeof(ProjectSLanguageCatalog))]
public sealed class ProjectSLanguageCatalogEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("defaultLanguageCode"));
        EditorGUILayout.HelpBox("Released languages are selectable. Development languages remain candidates; missing translations are reported as warnings. Select existing Unity Locale assets below.", MessageType.Info);
        SerializedProperty languages = serializedObject.FindProperty("languages");
        for (int index = 0; index < languages.arraySize; index++)
        {
            SerializedProperty language = languages.GetArrayElementAtIndex(index);
            SerializedProperty code = language.FindPropertyRelative("code");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            language.isExpanded = EditorGUILayout.Foldout(language.isExpanded,
                string.IsNullOrWhiteSpace(code.stringValue) ? "New language" : code.stringValue, true);
            if (language.isExpanded)
            {
                SerializedProperty localeGuid = language.FindPropertyRelative("localeAssetGuid");
                Locale locale = string.IsNullOrWhiteSpace(localeGuid.stringValue) ? null :
                    AssetDatabase.LoadAssetAtPath<Locale>(AssetDatabase.GUIDToAssetPath(localeGuid.stringValue));
                EditorGUI.BeginChangeCheck();
                Locale selected = (Locale)EditorGUILayout.ObjectField("Unity Locale", locale, typeof(Locale), false);
                if (EditorGUI.EndChangeCheck())
                {
                    localeGuid.stringValue = selected == null ? string.Empty : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(selected));
                    if (selected != null && string.IsNullOrWhiteSpace(code.stringValue)) code.stringValue = selected.Identifier.Code;
                }
                EditorGUILayout.PropertyField(code);
                EditorGUILayout.PropertyField(language.FindPropertyRelative("nativeName"));
                EditorGUILayout.PropertyField(language.FindPropertyRelative("state"));
                EditorGUILayout.PropertyField(language.FindPropertyRelative("fallbackCode"));
                EditorGUILayout.PropertyField(language.FindPropertyRelative("aliases"), true);
                EditorGUILayout.PropertyField(language.FindPropertyRelative("rightToLeft"));
                if (GUILayout.Button("Remove language"))
                {
                    languages.DeleteArrayElementAtIndex(index);
                    EditorGUILayout.EndVertical();
                    break;
                }
            }
            EditorGUILayout.EndVertical();
        }
        if (GUILayout.Button("Add development language"))
        {
            int index = languages.arraySize++;
            SerializedProperty language = languages.GetArrayElementAtIndex(index);
            language.isExpanded = true;
            language.FindPropertyRelative("code").stringValue = string.Empty;
            language.FindPropertyRelative("nativeName").stringValue = string.Empty;
            language.FindPropertyRelative("localeAssetGuid").stringValue = string.Empty;
            language.FindPropertyRelative("state").enumValueIndex = (int)ProjectSLanguageState.Development;
            language.FindPropertyRelative("fallbackCode").stringValue = serializedObject.FindProperty("defaultLanguageCode").stringValue;
            language.FindPropertyRelative("aliases").arraySize = 0;
            language.FindPropertyRelative("rightToLeft").boolValue = false;
        }
        serializedObject.ApplyModifiedProperties();
        foreach (string error in ((ProjectSLanguageCatalog)target).GetConfigurationErrors().Take(8))
            EditorGUILayout.HelpBox(error, MessageType.Error);
        if (GUILayout.Button("Validate all localization assets")) ProjectSLocalizationValidationWindow.ValidateAll();
    }
}
