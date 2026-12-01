using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Editor-only shortcut on the "=" cheat panel. It clones the last existing
/// cheat list button into the same grid and points it at the existing
/// PlayerAccountResetUI confirmation flow; it never resets anything itself.
/// </summary>
public sealed class CheatAccountResetButton : MonoBehaviour
{
#if UNITY_EDITOR
    const string CloneName = "List (AccountReset)";
    bool created;

    void OnEnable()
    {
        if (created) return;
        Transform group = transform.Find("Content/Group");
        if (group == null)
        {
            Debug.LogWarning("[Cheat] Content/Group was not found under the cheat panel.", this);
            return;
        }

        Button template = null;
        for (int i = group.childCount - 1; i >= 0 && template == null; i--)
            template = group.GetChild(i).GetComponent<Button>();
        if (template == null)
        {
            Debug.LogWarning("[Cheat] No cheat button was found to clone.", this);
            return;
        }

        GameObject clone = Instantiate(template.gameObject, group);
        clone.name = CloneName;
        clone.SetActive(true);

        TMP_Text label = clone.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.text = "계정 초기화";

        Button button = clone.GetComponent<Button>();
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(OpenAccountReset);
        created = true;
    }

    void OpenAccountReset()
    {
        var resetUi = FindFirstObjectByType<PlayerAccountResetUI>(FindObjectsInactive.Include);
        if (resetUi == null)
        {
            Debug.LogWarning("[Cheat] PlayerAccountResetUI was not found in this scene.", this);
            return;
        }
        if (!PlayerAccountResetUI.IsSupported)
        {
            Debug.LogWarning("[Cheat] Account reset is not supported by the current server session.", this);
            return;
        }
        gameObject.SetActive(false);
        resetUi.OpenConfirmation();
    }
#endif
}
