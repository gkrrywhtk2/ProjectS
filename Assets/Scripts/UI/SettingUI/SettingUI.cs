using DG.Tweening;
using System.Collections.Generic;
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
   private Button closeButton;
   private Canvas overlayCanvas;
   private Transform originalParent;
   private int originalSiblingIndex;
   private RectTransform settingsRect;
   private Vector2 originalAnchorMin;
   private Vector2 originalAnchorMax;
   private Vector2 originalPivot;
   private Vector2 originalAnchoredPosition;
   private Vector2 originalSizeDelta;
   private Vector3 originalLocalScale;
   private Quaternion originalLocalRotation;
   private bool hasTransformSnapshot;
   private readonly Dictionary<RectTransform, OverlayRectSnapshot> overlayPopups = new();
   private readonly List<RectTransform> pendingPopupRestores = new();

   private struct OverlayRectSnapshot
   {
      public Transform parent;
      public int siblingIndex;
      public Vector2 anchorMin;
      public Vector2 anchorMax;
      public Vector2 pivot;
      public Vector2 anchoredPosition;
      public Vector2 sizeDelta;
      public Vector3 localScale;
      public Quaternion localRotation;
      public Canvas canvas;
      public RenderMode renderMode;
      public Camera worldCamera;
      public bool overrideSorting;
      public int sortingLayerId;
      public int sortingOrder;
      public int targetDisplay;
   }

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
      BindCloseButton();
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
      if (closeButton != null)
      {
         closeButton.onClick.RemoveListener(CloseSettings);
         closeButton = null;
      }
      popupTween?.Kill();
      popupTween = null;

      if (popupPanel != null)
         popupPanel.localScale = popupOriginalScale;

      RestoreOverlayCanvas();
   }

   public void ShowAbove(Canvas referenceCanvas)
   {
      if (referenceCanvas == null) return;

      settingsRect = transform as RectTransform;
      if (settingsRect == null)
      {
         Debug.LogError("Settings UI needs a RectTransform to display above the title screen.", this);
         return;
      }

      if (overlayCanvas == null)
      {
         originalParent = transform.parent;
         originalSiblingIndex = transform.GetSiblingIndex();
         originalAnchorMin = settingsRect.anchorMin;
         originalAnchorMax = settingsRect.anchorMax;
         originalPivot = settingsRect.pivot;
         originalAnchoredPosition = settingsRect.anchoredPosition;
         originalSizeDelta = settingsRect.sizeDelta;
         originalLocalScale = settingsRect.localScale;
         originalLocalRotation = settingsRect.localRotation;
         hasTransformSnapshot = true;

         var canvasObject = new GameObject("SettingsOverlayCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
         overlayCanvas = canvasObject.GetComponent<Canvas>();
         overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
         overlayCanvas.overrideSorting = true;
         overlayCanvas.sortingLayerID = referenceCanvas.rootCanvas.sortingLayerID;
         overlayCanvas.sortingOrder = Mathf.Clamp(referenceCanvas.rootCanvas.sortingOrder + 1, -32768, 32767);
         overlayCanvas.targetDisplay = referenceCanvas.rootCanvas.targetDisplay;
         CopyCanvasScale(referenceCanvas.rootCanvas.GetComponent<CanvasScaler>(), canvasObject.GetComponent<CanvasScaler>());

         settingsRect.SetParent(canvasObject.transform, false);
         RestoreSettingsRectTransform();
      }
      else
      {
         overlayCanvas.sortingLayerID = referenceCanvas.rootCanvas.sortingLayerID;
         overlayCanvas.sortingOrder = Mathf.Clamp(referenceCanvas.rootCanvas.sortingOrder + 1, -32768, 32767);
      }

      settingsRect.SetAsLastSibling();
   }

   void RestoreOverlayCanvas()
   {
      pendingPopupRestores.Clear();
      RestoreOverlayPopups();
      if (hasTransformSnapshot && settingsRect != null && originalParent != null)
      {
         settingsRect.SetParent(originalParent, false);
         RestoreSettingsRectTransform();
         settingsRect.SetSiblingIndex(Mathf.Clamp(originalSiblingIndex, 0, originalParent.childCount - 1));
      }
      hasTransformSnapshot = false;
      originalParent = null;
      if (overlayCanvas != null)
      {
         Destroy(overlayCanvas.gameObject);
         overlayCanvas = null;
      }
      settingsRect = null;
   }

   public bool ShowPopupAbove(RectTransform popup)
   {
      if (overlayCanvas == null || popup == null || popup == settingsRect)
         return false;

      if (!overlayPopups.ContainsKey(popup))
         overlayPopups.Add(popup, CaptureRectTransform(popup));

      OverlayRectSnapshot snapshot = overlayPopups[popup];
      popup.SetParent(overlayCanvas.transform, false);
      ApplyRectTransform(popup, snapshot);
      if (snapshot.canvas != null)
      {
         snapshot.canvas.renderMode = overlayCanvas.renderMode;
         snapshot.canvas.worldCamera = overlayCanvas.worldCamera;
         snapshot.canvas.overrideSorting = true;
         snapshot.canvas.sortingLayerID = overlayCanvas.sortingLayerID;
         snapshot.canvas.sortingOrder = Mathf.Clamp(overlayCanvas.sortingOrder + 1, -32768, 32767);
         snapshot.canvas.targetDisplay = overlayCanvas.targetDisplay;
      }
      popup.SetAsLastSibling();
      return true;
   }

   public void RestorePopup(RectTransform popup)
   {
      if (popup == null || !overlayPopups.TryGetValue(popup, out OverlayRectSnapshot snapshot))
         return;

      pendingPopupRestores.Remove(popup);
      overlayPopups.Remove(popup);
      RestoreRectTransform(popup, snapshot);
   }

   public void DeferRestorePopup(RectTransform popup)
   {
      if (popup != null && overlayPopups.ContainsKey(popup) && !pendingPopupRestores.Contains(popup))
         pendingPopupRestores.Add(popup);
   }

   void LateUpdate()
   {
      if (pendingPopupRestores.Count == 0) return;
      var pending = new List<RectTransform>(pendingPopupRestores);
      pendingPopupRestores.Clear();
      foreach (RectTransform popup in pending)
      {
         if (popup != null) RestorePopup(popup);
      }
   }

   void RestoreOverlayPopups()
   {
      if (overlayPopups.Count == 0) return;
      var pending = new List<KeyValuePair<RectTransform, OverlayRectSnapshot>>(overlayPopups);
      overlayPopups.Clear();
      pendingPopupRestores.Clear();
      foreach (var entry in pending)
      {
         RectTransform popup = entry.Key;
         if (popup == null) continue;
         if (popup.gameObject.activeSelf)
            popup.gameObject.SetActive(false);
         RestoreRectTransform(popup, entry.Value);
      }
   }

   static OverlayRectSnapshot CaptureRectTransform(RectTransform rect)
   {
      Canvas canvas = rect.GetComponent<Canvas>();
      return new OverlayRectSnapshot
      {
         parent = rect.parent,
         siblingIndex = rect.GetSiblingIndex(),
         anchorMin = rect.anchorMin,
         anchorMax = rect.anchorMax,
         pivot = rect.pivot,
         anchoredPosition = rect.anchoredPosition,
         sizeDelta = rect.sizeDelta,
         localScale = rect.localScale,
         localRotation = rect.localRotation,
         canvas = canvas,
         renderMode = canvas != null ? canvas.renderMode : RenderMode.ScreenSpaceOverlay,
         worldCamera = canvas != null ? canvas.worldCamera : null,
         overrideSorting = canvas != null && canvas.overrideSorting,
         sortingLayerId = canvas != null ? canvas.sortingLayerID : 0,
         sortingOrder = canvas != null ? canvas.sortingOrder : 0,
         targetDisplay = canvas != null ? canvas.targetDisplay : 0
      };
   }

   static void ApplyRectTransform(RectTransform rect, OverlayRectSnapshot snapshot)
   {
      rect.anchorMin = snapshot.anchorMin;
      rect.anchorMax = snapshot.anchorMax;
      rect.pivot = snapshot.pivot;
      rect.anchoredPosition = snapshot.anchoredPosition;
      rect.sizeDelta = snapshot.sizeDelta;
      rect.localScale = snapshot.localScale;
      rect.localRotation = snapshot.localRotation;
   }

   static void RestoreRectTransform(RectTransform rect, OverlayRectSnapshot snapshot)
   {
      if (snapshot.parent == null) return;
      rect.SetParent(snapshot.parent, false);
      ApplyRectTransform(rect, snapshot);
      if (snapshot.canvas != null)
      {
         snapshot.canvas.renderMode = snapshot.renderMode;
         snapshot.canvas.worldCamera = snapshot.worldCamera;
         snapshot.canvas.overrideSorting = snapshot.overrideSorting;
         snapshot.canvas.sortingLayerID = snapshot.sortingLayerId;
         snapshot.canvas.sortingOrder = snapshot.sortingOrder;
         snapshot.canvas.targetDisplay = snapshot.targetDisplay;
      }
      rect.SetSiblingIndex(Mathf.Clamp(snapshot.siblingIndex, 0, snapshot.parent.childCount - 1));
   }

   void RestoreSettingsRectTransform()
   {
      if (!hasTransformSnapshot || settingsRect == null) return;
      settingsRect.anchorMin = originalAnchorMin;
      settingsRect.anchorMax = originalAnchorMax;
      settingsRect.pivot = originalPivot;
      settingsRect.anchoredPosition = originalAnchoredPosition;
      settingsRect.sizeDelta = originalSizeDelta;
      settingsRect.localScale = originalLocalScale;
      settingsRect.localRotation = originalLocalRotation;
   }

   static void CopyCanvasScale(CanvasScaler source, CanvasScaler destination)
   {
      if (destination == null) return;
      if (source == null)
      {
         destination.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
         destination.referenceResolution = new Vector2(1170f, 2532f);
         destination.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
         destination.matchWidthOrHeight = 0.5f;
         return;
      }

      destination.uiScaleMode = source.uiScaleMode;
      destination.referencePixelsPerUnit = source.referencePixelsPerUnit;
      destination.scaleFactor = source.scaleFactor;
      destination.referenceResolution = source.referenceResolution;
      destination.screenMatchMode = source.screenMatchMode;
      destination.matchWidthOrHeight = source.matchWidthOrHeight;
      destination.physicalUnit = source.physicalUnit;
      destination.fallbackScreenDPI = source.fallbackScreenDPI;
      destination.defaultSpriteDPI = source.defaultSpriteDPI;
      destination.dynamicPixelsPerUnit = source.dynamicPixelsPerUnit;
   }

   void BindCloseButton()
   {
      closeButton = GetComponentsInChildren<Button>(true).FirstOrDefault(button => button != null && button.name == "Button_Close03");
      if (closeButton != null)
         closeButton.onClick.AddListener(CloseSettings);
   }

   void CloseSettings()
   {
      gameObject.SetActive(false);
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
