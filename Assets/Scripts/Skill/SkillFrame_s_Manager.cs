using System.Collections.Generic;
using UnityEngine;

public class SkillFrame_s_Manager : MonoBehaviour
{
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private List<int> assignedSkillIds = new();
    public SkillFrame_s[] skillFrames;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        CacheReferences();

        if (gameStateManager != null)
        {
            gameStateManager.StateChanged += HandleGameStateChanged;
        }
    }

    void Start()
    {
        Refresh();
    }

    void Update()
    {
        RefreshRuntimeState();
    }

    void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }
    }

    public void Refresh()
    {
        CacheReferences();

        if (skillFrames == null)
        {
            return;
        }

        EnsureFrameAssignments();
        ClearInactiveAssignments();

        if (skillManager != null)
        {
            foreach (SkillManager.RuntimeSkillSlot slot in skillManager.RuntimeSkillSlots)
            {
                if (slot == null || !slot.IsUnlocked || !slot.IsActive)
                {
                    continue;
                }

                if (IsAssigned(slot.SkillId))
                {
                    continue;
                }

                int emptyIndex = FindEmptyAssignmentIndex();
                if (emptyIndex < 0)
                {
                    break;
                }

                assignedSkillIds[emptyIndex] = slot.SkillId;
            }
        }

        ApplyAssignmentsToFrames();
    }

    void EnsureFrameAssignments()
    {
        int frameCount = skillFrames.Length;
        while (assignedSkillIds.Count < frameCount)
        {
            assignedSkillIds.Add(-1);
        }

        while (assignedSkillIds.Count > frameCount)
        {
            assignedSkillIds.RemoveAt(assignedSkillIds.Count - 1);
        }
    }

    void ClearInactiveAssignments()
    {
        for (int index = 0; index < assignedSkillIds.Count; index++)
        {
            int skillId = assignedSkillIds[index];
            if (skillId < 0)
            {
                continue;
            }

            if (FindActiveSlot(skillId) == null)
            {
                assignedSkillIds[index] = -1;
            }
        }
    }

    void ApplyAssignmentsToFrames()
    {
        for (int index = 0; index < skillFrames.Length; index++)
        {
            SkillFrame_s skillFrame = skillFrames[index];
            if (skillFrame == null)
            {
                continue;
            }

            int skillId = assignedSkillIds[index];
            SkillManager.RuntimeSkillSlot slot = FindActiveSlot(skillId);
            if (slot == null || !slot.TryGetRuntimeManager(out ISkillRuntimeManager runtimeManager))
            {
                assignedSkillIds[index] = -1;
                skillFrame.SetEmpty();
                continue;
            }

            skillFrame.Init(slot.SkillDefinition, runtimeManager);
        }
    }

    bool IsAssigned(int skillId)
    {
        for (int index = 0; index < assignedSkillIds.Count; index++)
        {
            if (assignedSkillIds[index] == skillId)
            {
                return true;
            }
        }

        return false;
    }

    int FindEmptyAssignmentIndex()
    {
        for (int index = 0; index < assignedSkillIds.Count; index++)
        {
            if (assignedSkillIds[index] < 0)
            {
                return index;
            }
        }

        return -1;
    }

    SkillManager.RuntimeSkillSlot FindActiveSlot(int skillId)
    {
        if (skillManager == null || skillId < 0)
        {
            return null;
        }

        foreach (SkillManager.RuntimeSkillSlot slot in skillManager.RuntimeSkillSlots)
        {
            if (slot != null && slot.SkillId == skillId && slot.IsUnlocked && slot.IsActive)
            {
                return slot;
            }
        }

        return null;
    }

    public void RefreshRuntimeState()
    {
        if (skillFrames == null)
        {
            return;
        }

        foreach (SkillFrame_s skillFrame in skillFrames)
        {
            skillFrame?.RefreshRuntimeState();
        }
    }

    void CacheReferences()
    {
        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }

    void HandleGameStateChanged(GameState state)
    {
        if (state == GameState.Playing)
        {
            Refresh();
        }
    }
}
