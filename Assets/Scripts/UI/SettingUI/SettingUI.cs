using DG.Tweening;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

public class SettingUI : MonoBehaviour
{
   public LanguageList_Button[] buttons;
   public TMP_Text languageTitle;
   public TMP_Text selectedLanguageLabel;
   public Image flag;

   [SerializeField] private RectTransform popupPanel;
   [SerializeField, Range(0f, 1f)] private float popupStartScale = 0.85f;
   [SerializeField, Min(0f)] private float popupDuration = 0.3f;

   private Vector3 popupOriginalScale;
   private Tween popupTween;

   private void Awake()
   {
      EnsureLanguageRows();
      if (popupPanel != null)
         popupOriginalScale = popupPanel.localScale;
   }

   /// <summary>Reuse authored rows and create missing released catalog rows once per settings list.</summary>
   public void EnsureLanguageRows()
   {
      var template = buttons?.FirstOrDefault(b => b != null);
      if (template == null) return;
      var parent = template.transform.parent;
      var rows = parent.GetComponentsInChildren<LanguageList_Button>(true).ToList();
      foreach (var language in ProjectSLanguageCatalog.Load().Languages)
      {
         if (language.State != ProjectSLanguageState.Released || rows.Any(b => b.LocaleCode == language.Code)) continue;
         var row = Instantiate(template, parent, false);
         row.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
         row.ConfigureLanguage(language); rows.Add(row);
      }
      buttons = rows.Where(b => ProjectSLanguageCatalog.Load().GetReleasedCode(b.LocaleCode) != null).ToArray();
      foreach (var row in rows) row.gameObject.SetActive(buttons.Contains(row));
      PrepareScrolling(parent as RectTransform, rows.Count);
   }

   static void PrepareScrolling(RectTransform parent, int count)
   {
      var grid = parent.GetComponent<GridLayoutGroup>();
      if (grid == null || !grid.enabled || parent.GetComponent<ScrollRect>() != null) return;
      int columns = grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount ? grid.constraintCount
         : Mathf.Max(1, Mathf.FloorToInt((parent.rect.width - grid.padding.horizontal + grid.spacing.x) / (grid.cellSize.x + grid.spacing.x)));
      float height = grid.padding.vertical + Mathf.CeilToInt((float)count / columns) * (grid.cellSize.y + grid.spacing.y) - grid.spacing.y;
      if (height <= parent.rect.height) return; // The existing two-column slots already accommodate eight languages.
      var content = new GameObject("Language content", typeof(RectTransform), typeof(GridLayoutGroup));
      content.transform.SetParent(parent, false); var rect = (RectTransform)content.transform;
      rect.anchorMin = new Vector2(0, 1); rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, 1);
      rect.sizeDelta = new Vector2(0, height); rect.anchoredPosition = Vector2.zero;
      var layout = content.GetComponent<GridLayoutGroup>();
      layout.cellSize = grid.cellSize; layout.spacing = grid.spacing; layout.padding = grid.padding;
      layout.childAlignment = grid.childAlignment; layout.startAxis = grid.startAxis; layout.startCorner = grid.startCorner;
      layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount; layout.constraintCount = columns;
      grid.enabled = false;
      foreach (var row in parent.GetComponentsInChildren<LanguageList_Button>(true)) row.transform.SetParent(rect, false);
      parent.gameObject.AddComponent<RectMask2D>();
      var scroll = parent.gameObject.AddComponent<ScrollRect>();
      scroll.content = rect; scroll.viewport = parent; scroll.horizontal = false; scroll.vertical = true;
      scroll.movementType = ScrollRect.MovementType.Clamped;
      var background = parent.GetComponent<Image>() ?? parent.gameObject.AddComponent<Image>();
      background.color = Color.clear; background.raycastTarget = true;
   }

   private void OnEnable()
   {
      if (popupPanel == null)
         return;

      popupTween?.Kill();
      popupPanel.localScale = popupOriginalScale * popupStartScale;
      popupTween = popupPanel.DOScale(popupOriginalScale, popupDuration)
         .SetEase(Ease.OutBack)
         .SetUpdate(true)
         .SetLink(gameObject, LinkBehaviour.KillOnDisable);
   }

   private void OnDisable()
   {
      popupTween?.Kill();
      popupTween = null;

      if (popupPanel != null)
         popupPanel.localScale = popupOriginalScale;
   }

   public void RefreshLanguage(Locale locale)
   {
      string code = locale != null ? locale.Identifier.Code : string.Empty;

      if (buttons != null)
      {
         foreach (var button in buttons)
         {
            if (button != null)
            {
               bool selected = button.LocaleCode == code;
               button.SetSelected(selected);
               if (selected && flag != null && button.countryFlag != null)
               {
                  flag.sprite = button.countryFlag.sprite;
                  flag.gameObject.SetActive(flag.sprite != null);
                  if (!string.IsNullOrEmpty(ProjectSLanguageCatalog.Load()?.Find(code)?.FlagResourcePath))
                     flag.preserveAspect = true;
               }
            }
         }
      }

      if (languageTitle != null)
      {
         languageTitle.text = ProjectSLocalization.RuntimeForLocale("settings.language", code);
      }

      if (selectedLanguageLabel != null)
      {
         selectedLanguageLabel.text = ProjectSLanguageCatalog.Load()?.Find(code)?.PickerLabel
            ?? locale?.LocaleName ?? code;
         // Its native-language typeface changes with the name itself.
         var style = selectedLanguageLabel.GetComponent<UiTextStyle>();
         if (style != null) style.SetNativeLabelLocale(
            ProjectSLanguageCatalog.Load()?.GetReleasedCode(code) ?? ProjectSLocalization.SelectedCode);
      }
   }
}
