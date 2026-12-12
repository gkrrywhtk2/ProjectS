using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

/// <summary>Consumes repeat taps while the newly revealed lobby settles into user control.</summary>
[DisallowMultipleComponent]
public sealed class StartupInputGuard : GraphicRaycaster
{
    public static StartupInputGuard Current { get; private set; }

    double releaseAfter;
    EventSystem guardedEventSystem;
    bool previousSendNavigationEvents;
    bool pointerActiveLastFrame;
    bool released;
    Canvas inputCanvas;
    [SerializeField] Image inputSurface;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Current = null;

    public StartupInputGuard BlockFor(float seconds)
    {
        if (seconds <= 0f) return null;
        double deadline = Time.realtimeSinceStartupAsDouble + seconds;
        if (Current != null)
        {
            Current.releaseAfter = System.Math.Max(Current.releaseAfter, deadline);
            Current.BlockNavigation();
            return Current;
        }

        // Only the input guard outlives the title canvas after a successful tap.
        transform.SetParent(null, false);
        DontDestroyOnLoad(gameObject);
        inputCanvas = GetComponent<Canvas>();
        releaseAfter = deadline;
        Current = this;
        gameObject.SetActive(true);
        BlockNavigation();
        pointerActiveLastFrame = HasPointerActivityThisFrame();
        return this;
    }

    public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList)
    {
        if (released || !isActiveAndEnabled || inputSurface == null) return;
        // A newly enabled Image has native depth -1 until its first render, so
        // the default GraphicRaycaster would miss another tap in this update.
        // This guard always covers the entire screen and can report its hit now.
        resultAppendList.Add(new RaycastResult
        {
            gameObject = inputSurface.gameObject,
            module = this,
            distance = 0f,
            index = resultAppendList.Count,
            depth = int.MaxValue,
            sortingLayer = inputCanvas.sortingLayerID,
            sortingOrder = inputCanvas.sortingOrder,
            screenPosition = eventData.position
        });
    }

    void LateUpdate()
    {
        BlockNavigation();
        bool pointerActive = HasPointerActivityThisFrame();
        bool recentlyActive = pointerActiveLastFrame;
        pointerActiveLastFrame = pointerActive;
        // Let the EventSystem consume this frame's pointer events first. Even a
        // quick down/up in one frame must stay on the guard, including at expiry.
        if (Time.realtimeSinceStartupAsDouble < releaseAfter || pointerActive || recentlyActive) return;
        Release();
    }

    void BlockNavigation()
    {
        EventSystem current = EventSystem.current;
        if (guardedEventSystem == current) return;
        RestoreNavigation();
        guardedEventSystem = current;
        if (guardedEventSystem == null) return;
        previousSendNavigationEvents = guardedEventSystem.sendNavigationEvents;
        guardedEventSystem.sendNavigationEvents = false;
        guardedEventSystem.SetSelectedGameObject(null);
    }

    void RestoreNavigation()
    {
        if (guardedEventSystem != null)
            guardedEventSystem.sendNavigationEvents = previousSendNavigationEvents;
        guardedEventSystem = null;
    }

    static bool HasPointerActivityThisFrame()
    {
        bool active = false;
#if ENABLE_INPUT_SYSTEM
        // Read every control, even during the timed block. Input System starts
        // tracking fast press/release transitions only after these first reads.
        foreach (InputDevice device in InputSystem.devices)
        {
            if (device is Touchscreen screen)
            {
                foreach (var touch in screen.touches)
                    active |= IsActive(touch.press);
            }
            else if (device is Mouse mouse)
            {
                active |= IsActive(mouse.leftButton);
                active |= IsActive(mouse.rightButton);
                active |= IsActive(mouse.middleButton);
            }
            else if (device is Pointer pointer) active |= IsActive(pointer.press);
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        for (int button = 0; button < 3; button++)
            if (Input.GetMouseButton(button) || Input.GetMouseButtonDown(button) || Input.GetMouseButtonUp(button))
                active = true;
        for (int index = 0; index < Input.touchCount; index++)
            if (Input.GetTouch(index).phase != UnityEngine.TouchPhase.Canceled) active = true;
#endif
        return active;
    }

#if ENABLE_INPUT_SYSTEM
    static bool IsActive(ButtonControl button)
    {
        if (button == null) return false;
        bool pressed = button.wasPressedThisFrame;
        bool releasedThisFrame = button.wasReleasedThisFrame;
        return button.isPressed || pressed || releasedThisFrame;
    }
#endif

    public void Release()
    {
        if (released) return;
        released = true;
        RestoreNavigation();
        if (Current == this) Current = null;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        RestoreNavigation();
        if (Current == this) Current = null;
    }

    protected override void OnDestroy()
    {
        RestoreNavigation();
        base.OnDestroy();
    }
}
