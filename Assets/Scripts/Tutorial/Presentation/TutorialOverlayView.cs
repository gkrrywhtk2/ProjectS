using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using UnityEngine.InputSystem;

// All visuals are authored instances of the downloaded GUI Pro Super Casual assets.
public sealed class TutorialOverlayView : MonoBehaviour
{
    [SerializeField] GameObject dialogueRoot, portraitRoot, legacySkipRoot, gestureRoot, legacyPlayRoot;
    [SerializeField] RectTransform dialogueBubble, gestureBubble, hand, aimTarget, expTarget, boxHpTarget;
    [SerializeField] TMP_Text dialogueText, gestureText, continueLabel, helpLabel;
    [SerializeField] Image dialogueDim, gestureDim;
    [SerializeField] Button continueButton, helpButton;
    [SerializeField] GameObject networkRoot;
    [SerializeField] TMP_Text networkTitle, networkBody, networkRetryLabel;
    [SerializeField] Button networkRetryButton;
    [SerializeField] Canvas canvas;
    [SerializeField] Canvas choiceCanvas;
    [SerializeField] Button lobbyStageButton;
    [SerializeField] GameObject dialogueArrow;
    [SerializeField] RectTransform dragGuide;
    readonly Vector3[] corners = new Vector3[4];
    RectTransform hintTarget;
    string dialogueKey, gestureKey, buttonKey;
    float gestureElapsed;
    IDisposable speechPause;
    GameStateManager gameState;
    Color authoredDimColor;
    int shownFrame, continuedFrame = -1;
    bool tapArmed, touchTap;
    Vector2 tapStart;
    bool modal, hintIsChoice, networkFailure;
    bool IsChoiceGuidance => !modal && choiceCanvas != null
        && dialogueRoot.transform.parent == choiceCanvas.transform
        && dialogueKey != null && dialogueKey.StartsWith("choice.", StringComparison.Ordinal);
    public bool WaitingForTap { get; private set; }
    public bool ChangingVisibility { get; private set; }
    Transform dialogueParent, gestureParent, helpParent;
    public event Action Continued, HelpRequested, NetworkRetried, GuidanceDismissed;
    public void BindGameState(GameStateManager state) { gameState = state; }
    public RectTransform AimTarget => aimTarget;
    public bool IsAvailable => dialogueRoot != null && gestureRoot != null;

    void Awake()
    {
        authoredDimColor = dialogueDim.color;
        dialogueParent = dialogueRoot.transform.parent; gestureParent = gestureRoot.transform.parent;
        helpParent = helpButton.transform.parent;
        continueButton.onClick.AddListener(Continue);
        helpButton.onClick.AddListener(Help);
        networkRetryButton.onClick.AddListener(RetryNetwork);
        if (lobbyStageButton != null) lobbyStageButton.onClick.AddListener(StopGesture);
        HideAll();
    }
    void OnEnable() { LocalizationSettings.SelectedLocaleChanged += LocaleChanged; }
    void OnDisable() { LocalizationSettings.SelectedLocaleChanged -= LocaleChanged; ReleaseSpeechPause(); }
    void OnApplicationFocus(bool focused) { if (!focused) tapArmed = false; }
    void OnApplicationPause(bool paused) { if (paused) tapArmed = false; }
    void OnDestroy()
    {
        if (continueButton != null) continueButton.onClick.RemoveListener(Continue);
        if (helpButton != null) helpButton.onClick.RemoveListener(Help);
        if (networkRetryButton != null) networkRetryButton.onClick.RemoveListener(RetryNetwork);
        if (lobbyStageButton != null) lobbyStageButton.onClick.RemoveListener(StopGesture);
    }
    void Continue()
    {
        if (!dialogueRoot.activeInHierarchy || Time.frameCount <= shownFrame || continuedFrame == Time.frameCount) return;
        if (modal && string.IsNullOrEmpty(buttonKey)) return; // Saving must finish before advancing.
        continuedFrame = Time.frameCount; tapArmed = false;
        if (!modal) { HideAll(); GuidanceDismissed?.Invoke(); }
        else if (networkFailure) NetworkRetried?.Invoke();
        else Continued?.Invoke();
    }
    void BeginSpeech()
    {
        WaitingForTap = !IsChoiceGuidance && (!modal || !string.IsNullOrEmpty(buttonKey));
        shownFrame = Time.frameCount; tapArmed = false;
        helpButton.gameObject.SetActive(false);
        ChangingVisibility = true;
        try { if (speechPause == null && gameState != null) speechPause = gameState.AcquirePause(); }
        finally { ChangingVisibility = false; }
    }
    void ReleaseSpeechPause()
    {
        ChangingVisibility = true;
        try { var lease = speechPause; speechPause = null; lease?.Dispose(); }
        finally { ChangingVisibility = false; }
    }
    void Help() { HelpRequested?.Invoke(); }
    void RetryNetwork() { NetworkRetried?.Invoke(); }
    void LocaleChanged(Locale _) { RefreshText(); }

    public void Validate()
    {
        if (dialogueRoot == null || portraitRoot == null || legacySkipRoot == null || gestureRoot == null
            || legacyPlayRoot == null || dialogueBubble == null || gestureBubble == null || hand == null
            || dialogueText == null || gestureText == null || continueLabel == null || helpLabel == null
            || dialogueDim == null || gestureDim == null || continueButton == null || helpButton == null
            || networkRoot == null || networkTitle == null || networkBody == null || networkRetryLabel == null
            || networkRetryButton == null || canvas == null || aimTarget == null || expTarget == null || boxHpTarget == null)
            throw new InvalidOperationException("Tutorial UI bindings are incomplete.");
    }
    public void HideAll()
    {
        StopGesture();
        WaitingForTap = false; tapArmed = false; modal = false; networkFailure = false;
        RestoreParents();
        dialogueRoot.SetActive(false); networkRoot.SetActive(false); helpButton.gameObject.SetActive(false);
        legacySkipRoot.SetActive(false); legacyPlayRoot.SetActive(false);
        ReleaseSpeechPause();
    }
    public void ShowGoal(int wave)
    {
        HideAll();
        modal = false; dialogueKey = "wave." + wave; buttonKey = null;
        
        dialogueRoot.SetActive(true); portraitRoot.SetActive(true);
        continueButton.gameObject.SetActive(false);
        PlaceBubble(false); RefreshText(); BeginSpeech();
        ShowHand(wave == 4 ? boxHpTarget : aimTarget, false);
    }
    public void ShowChoice(int index)
    {
        StopGesture();
        if (choiceCanvas != null)
        {
            dialogueRoot.transform.SetParent(choiceCanvas.transform, false);
            gestureRoot.transform.SetParent(choiceCanvas.transform, false);
            helpButton.transform.SetParent(choiceCanvas.transform, false);
        }
        dialogueRoot.SetActive(true); dialogueRoot.transform.SetAsLastSibling();
        helpButton.transform.SetAsLastSibling(); gestureRoot.transform.SetAsLastSibling();
        modal = false; dialogueKey = "choice." + (index + 1); buttonKey = null;
        portraitRoot.SetActive(true); continueButton.gameObject.SetActive(false);
        PlaceBubble(false); RefreshText(); BeginSpeech();
    }
    public void ShowChoiceHand(RectTransform target) { if ((WaitingForTap || IsChoiceGuidance) && target != null) ShowHand(target, true); }
    void RestoreParents()
    {
        if (dialogueParent != null && dialogueRoot.transform.parent != dialogueParent) dialogueRoot.transform.SetParent(dialogueParent, false);
        if (gestureParent != null && gestureRoot.transform.parent != gestureParent) gestureRoot.transform.SetParent(gestureParent, false);
        if (helpParent != null && helpButton.transform.parent != helpParent) helpButton.transform.SetParent(helpParent, false);
    }
    public void ShowModal(string textKey, string actionKey)
    {
        HideAll(); modal = true; dialogueKey = textKey; buttonKey = actionKey;
        dialogueRoot.SetActive(true); portraitRoot.SetActive(true);
        continueButton.gameObject.SetActive(!string.IsNullOrEmpty(actionKey));
        continueButton.interactable = !string.IsNullOrEmpty(actionKey);
        PlaceBubble(true); RefreshText(); BeginSpeech();
    }
    public void ShowNetworkError()
    { ShowModal("network.body", "network.retry"); networkFailure = true; }
    public void ShowGesture(int wave, RectTransform choiceTarget = null)
    {
        if (modal || networkRoot.activeSelf) return;
        StopGesture();
        hintIsChoice = choiceTarget != null;
        gestureKey = choiceTarget != null ? "choice." + (wave - 1)
            : wave == 2 ? "hint.upgrade" : wave == 3 ? "hint.skill" : wave == 4 ? "hint.box" : "hint.aim";
        dialogueRoot.SetActive(true); portraitRoot.SetActive(true);
        dialogueKey = gestureKey; PlaceBubble(false);
        RefreshText(); BeginSpeech();
        ShowHand(choiceTarget != null ? choiceTarget : wave == 4 ? boxHpTarget : aimTarget, hintIsChoice);
    }
    void ShowHand(RectTransform target, bool card)
    {
        hintTarget = target; hintIsChoice = card; gestureElapsed = 0;
        if (dragGuide != null) dragGuide.gameObject.SetActive(!card && target == aimTarget
            && (dialogueKey == "wave.1" || dialogueKey == "hint.aim"));
        gestureBubble.gameObject.SetActive(false);
        gestureRoot.SetActive(true); gestureDim.gameObject.SetActive(false); legacyPlayRoot.SetActive(false);
    }
    public void ShowLobbyGuide()
    {
        HideAll(); modal = false;
        if (lobbyStageButton == null || !lobbyStageButton.gameObject.activeInHierarchy) return;
        dialogueKey = "lobby"; buttonKey = null;
        dialogueRoot.SetActive(true); portraitRoot.SetActive(true);
        continueButton.gameObject.SetActive(false);
        PlaceBubble(false, true); RefreshText(); BeginSpeech();
        ShowHand(lobbyStageButton.transform as RectTransform, false);
    }
    public void StopGesture()
    { hintTarget = null; gestureRoot.SetActive(false); if (dragGuide != null) dragGuide.gameObject.SetActive(false); }

    // Consume a fresh press/release after the current message appears. The dim
    // catches UI raycasts for ordinary speech. Choice guidance instead leaves cards clickable.
    void LateUpdate()
    {
        if (!WaitingForTap || !dialogueRoot.activeInHierarchy || Time.frameCount <= shownFrame
            || StartupInputGuard.Current != null) return;
        var touch = Touchscreen.current?.primaryTouch;
        if (touch != null && touch.press.wasPressedThisFrame)
        { tapArmed = true; touchTap = true; tapStart = touch.position.ReadValue(); }
        else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        { tapArmed = true; touchTap = false; tapStart = Mouse.current.position.ReadValue(); }
        if (!tapArmed) return;
        bool released = touchTap ? touch != null && touch.press.wasReleasedThisFrame
            : Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame;
        if (!released) return;
        tapArmed = false;
        if (touchTap && touch.phase.ReadValue() != UnityEngine.InputSystem.TouchPhase.Ended) return;
        Vector2 end = touchTap ? touch.position.ReadValue() : Mouse.current.position.ReadValue();
        if (Vector2.Distance(tapStart, end) <= 30f) Continue();
    }
    void Update()
    {
        if (hintTarget == null || !gestureRoot.activeSelf) return;
        gestureElapsed += Time.unscaledDeltaTime;
        if (!hintTarget.gameObject.activeInHierarchy) { StopGesture(); return; }
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 targetPoint = hintTarget.rect.center;
        if (hintIsChoice) targetPoint.x -= hintTarget.rect.width * .34f;
        Vector3 world = hintTarget.TransformPoint(targetPoint);
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, world);
        var parent = hand.parent as RectTransform;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, camera, out Vector2 local))
        {
            hand.localPosition = local + new Vector2(40 + 55 * Mathf.Sin(gestureElapsed * Mathf.PI * 2 / 1.2f), -90);
            if (dragGuide != null && dragGuide.gameObject.activeSelf)
            {
                dragGuide.localPosition = local + new Vector2(0, 55);
                ClampToSafeArea(dragGuide);
            }
        }
        ClampToSafeArea(hand);
    }
    void PlaceBubble(bool dialogue, bool lobby = false)
    {
        // Reuse the authored Dimmed behind the speaker. Card selection already
        // owns a dim behind its cards; adding ours would darken the cards twice.
        bool choiceOwnsDim = choiceCanvas != null && dialogueRoot.transform.parent == choiceCanvas.transform;
        dialogueDim.gameObject.SetActive(true);
        dialogueDim.color = choiceOwnsDim ? new Color(authoredDimColor.r, authoredDimColor.g, authoredDimColor.b, 0) : authoredDimColor;
        dialogueDim.raycastTarget = !choiceOwnsDim;
        var portrait = (RectTransform)portraitRoot.transform;
        Vector2 anchor = dialogue ? new Vector2(.5f, .5f) : new Vector2(.5f, lobby ? 0 : 1);
        float y = dialogue ? 20 : lobby ? 820 : -480;
        dialogueBubble.anchorMin = dialogueBubble.anchorMax = anchor;
        dialogueBubble.pivot = new Vector2(.5f, .5f);
        dialogueBubble.anchoredPosition = new Vector2(140, y);
        dialogueBubble.sizeDelta = new Vector2(670, dialogue ? 270 : 200);
        portrait.anchorMin = portrait.anchorMax = anchor;
        portrait.pivot = new Vector2(.5f, .5f);
        portrait.anchoredPosition = new Vector2(-350, y);
        portrait.sizeDelta = Vector2.one * 275;
        portrait.localScale = Vector3.one * (dialogue ? 1f : 200f / 275f);
        // Combat instructions sit above the box row, following the authored aim area.
        // Choice guidance stays above the cards; modal and lobby layouts keep their own anchors.
        if (!dialogue && !lobby && !choiceOwnsDim && aimTarget != null)
        {
            Vector3 target = aimTarget.TransformPoint(aimTarget.rect.center);
            Vector3 bubbleLocal = dialogueBubble.parent.InverseTransformPoint(target);
            Vector3 portraitLocal = portrait.parent.InverseTransformPoint(target);
            dialogueBubble.localPosition = new Vector3(bubbleLocal.x + 140, bubbleLocal.y + 350, 0);
            portrait.localPosition = new Vector3(portraitLocal.x - 350, portraitLocal.y + 350, 0);
        }
        if (dialogueArrow != null) dialogueArrow.SetActive(true);
        // Move the pair together so the tail continues to point at its speaker.
        Vector2 before = dialogueBubble.anchoredPosition;
        ClampToSafeArea(dialogueBubble);
        portrait.anchoredPosition += dialogueBubble.anchoredPosition - before;
        before = portrait.anchoredPosition;
        ClampToSafeArea(portrait);
        dialogueBubble.anchoredPosition += portrait.anchoredPosition - before;
        ClampToSafeArea(helpButton.transform as RectTransform);
    }
    void ClampToSafeArea(RectTransform rect)
    {
        if (rect == null || rect.parent is not RectTransform parent) return;
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        rect.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        Rect safe = Screen.safeArea;
        Vector2 shift = new Vector2(min.x < safe.xMin ? safe.xMin - min.x : max.x > safe.xMax ? safe.xMax - max.x : 0,
            min.y < safe.yMin ? safe.yMin - min.y : max.y > safe.yMax ? safe.yMax - max.y : 0);
        if (shift == Vector2.zero) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, min, camera, out Vector2 a);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, min + shift, camera, out Vector2 b);
        rect.anchoredPosition += b - a;
    }
    void RefreshText()
    {
        Set(dialogueText, dialogueKey); Set(gestureText, gestureKey); Set(continueLabel, buttonKey);
        Set(helpLabel, "help"); Set(networkTitle, "network.title"); Set(networkBody, "network.body"); Set(networkRetryLabel, "network.retry");
    }
    static void Set(TMP_Text label, string key)
    {
        if (label == null) return;
        label.text = TutorialText.Get(key);
        label.GetComponent<UiTextStyle>()?.Apply();
    }
}
