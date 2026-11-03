using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class TutorialPauseExit : MonoBehaviour
{
    [SerializeField] Button button;
    [SerializeField] TMP_Text label;
    void OnEnable()
    {
        button.onClick.AddListener(Exit);
        LocalizationSettings.SelectedLocaleChanged += Refresh;
        Refresh(null);
    }
    void OnDisable()
    {
        button.onClick.RemoveListener(Exit);
        LocalizationSettings.SelectedLocaleChanged -= Refresh;
    }
    void Exit() { CombatSessionContext.RequestExit(); }
    void Refresh(Locale _)
    {
        label.text = TutorialText.Get(CombatSessionContext.TutorialMode == TutorialMode.FirstRun ? "return.title" : "return.menu");
        label.GetComponent<UiTextStyle>()?.Apply();
    }
}
