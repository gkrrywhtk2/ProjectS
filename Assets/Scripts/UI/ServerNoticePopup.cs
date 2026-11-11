using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Creates a server notice from the game's authored confirmation artwork.</summary>
public static class ServerNoticePopup
{
    public static GameObject Create(Transform parent, string name, Action action,
        out TMP_Text title, out TMP_Text body, out TMP_Text actionLabel)
    {
        var prefab = Resources.Load<GameObject>("UI/ServerNoticePopup");
        if (prefab == null) throw new InvalidOperationException("Server notice popup prefab is missing.");
        GameObject root = UnityEngine.Object.Instantiate(prefab, parent, false);
        root.name = name;
        root.SetActive(false);
        Transform panel = root.transform.Find("Popup04_TopBar");
        title = panel.Find("Top/Text_Title").GetComponent<TMP_Text>();
        body = panel.Find("Text_Info").GetComponent<TMP_Text>();
        Transform buttons = panel.Find("HorizatialLayout");
        buttons.Find("Cancel").gameObject.SetActive(false);
        Button confirm = buttons.Find("Confirm").GetComponent<Button>();
        // The source confirmation has persistent actions belonging to another screen.
        confirm.onClick = new Button.ButtonClickedEvent();
        confirm.onClick.AddListener(() => action());
        actionLabel = confirm.transform.Find("Text (TMP)").GetComponent<TMP_Text>();
        return root;
    }
}
