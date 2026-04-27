using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SkillTraitUpgradeManager))]
public class SkillTraitUpgradeManagerEditor : Editor
{
    int selectedCandidateIndex = -1;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        SkillTraitUpgradeManager upgradeManager = (SkillTraitUpgradeManager)target;

        EditorGUILayout.Space(12f);
        EditorGUILayout.LabelField("Runtime Test", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Log Available"))
            {
                upgradeManager.LogAllAvailableUpgradeCandidates();
                MarkDirty(upgradeManager);
            }

            if (GUILayout.Button("Log Random"))
            {
                upgradeManager.LogRandomUpgradeCandidates();
                selectedCandidateIndex = upgradeManager.CurrentCandidates.Count > 0 ? 0 : -1;
                MarkDirty(upgradeManager);
            }
        }

        DrawCandidateToggles(upgradeManager);
    }

    void DrawCandidateToggles(SkillTraitUpgradeManager upgradeManager)
    {
        IReadOnlyList<TraitUpgradeCandidate> candidates = upgradeManager.CurrentCandidates;

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Selected Random Candidates", EditorStyles.boldLabel);

        if (candidates.Count == 0)
        {
            EditorGUILayout.HelpBox("Click Log Random to show selectable candidate buttons.", MessageType.Info);
            return;
        }

        for (int index = 0; index < candidates.Count; index++)
        {
            bool isSelected = selectedCandidateIndex == index;
            bool shouldSelect = GUILayout.Toggle(isSelected, candidates[index].ToString(), "Button");
            if (shouldSelect && !isSelected)
            {
                selectedCandidateIndex = index;
            }
        }

        EditorGUILayout.Space(4f);
        using (new EditorGUI.DisabledScope(selectedCandidateIndex < 0 || selectedCandidateIndex >= candidates.Count))
        {
            if (GUILayout.Button("Apply Selected Candidate"))
            {
                Undo.RecordObject(upgradeManager, "Apply Skill Trait Upgrade Candidate");

                if (upgradeManager.TryApplyCurrentCandidate(selectedCandidateIndex))
                {
                    upgradeManager.GenerateUpgradeCandidates();
                    selectedCandidateIndex = upgradeManager.CurrentCandidates.Count > 0 ? 0 : -1;
                    MarkDirty(upgradeManager);
                }
            }
        }
    }

    static void MarkDirty(UnityEngine.Object targetObject)
    {
        EditorUtility.SetDirty(targetObject);
    }
}
