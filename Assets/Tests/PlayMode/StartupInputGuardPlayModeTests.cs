#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif
using Object = UnityEngine.Object;

public sealed class StartupInputGuardPlayModeTests
{
#if ENABLE_INPUT_SYSTEM
    readonly List<GameObject> owned = new();
    readonly List<InputDevice> disabledPointers = new();
    StartupInputGuard inputGuard;
    EventSystem eventSystem;
    EventSystem previousEventSystem;
    InputSettings.BackgroundBehavior previousBackgroundBehavior;
    InputSettings.EditorInputBehaviorInPlayMode previousEditorInputBehavior;
    Mouse mouse;
    Touchscreen touchscreen;
    float previousTimeScale;

    [SetUp]
    public void SetUp()
    {
        if (!Application.isPlaying) Assert.Ignore("Run startup input checks in Play Mode.");
        StartupInputGuard.Current?.Release();
        var title = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Title_Loading.prefab");
        inputGuard = Object.Instantiate(title.GetComponentInChildren<StartupInputGuard>(true));
        Own(inputGuard.gameObject);
        previousTimeScale = Time.timeScale;
        previousEventSystem = EventSystem.current;
        previousBackgroundBehavior = InputSystem.settings.backgroundBehavior;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        previousEditorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        foreach (InputDevice device in InputSystem.devices)
        {
            if (device is UnityEngine.InputSystem.Pointer && device.enabled)
            {
                disabledPointers.Add(device);
                InputSystem.DisableDevice(device);
            }
        }
        mouse = InputSystem.AddDevice<Mouse>("Startup guard test mouse");
        mouse.MakeCurrent();
        var events = Own(new GameObject("Startup guard test events", typeof(EventSystem)));
        eventSystem = events.GetComponent<EventSystem>();
        EventSystem.current = eventSystem;
        UpdateInput();
    }

    [TearDown]
    public void TearDown()
    {
        StartupInputGuard.Current?.Release();
        if (touchscreen != null && touchscreen.added) InputSystem.RemoveDevice(touchscreen);
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        for (int index = owned.Count - 1; index >= 0; index--)
            if (owned[index] != null) Object.DestroyImmediate(owned[index]);
        owned.Clear();
        if (previousEventSystem != null) EventSystem.current = previousEventSystem;
        foreach (InputDevice device in disabledPointers)
            if (device.added) InputSystem.EnableDevice(device);
        disabledPointers.Clear();
        InputSystem.settings.backgroundBehavior = previousBackgroundBehavior;
        InputSystem.settings.editorInputBehaviorInPlayMode = previousEditorInputBehavior;
        Time.timeScale = previousTimeScale;
        mouse = null;
        touchscreen = null;
    }

    [Test]
    public void RapidRepeatTapsAndAHeldPointerKeepTheGuardUntilAnIdleInputUpdate()
    {
        Time.timeScale = 0f;
        SendMouse(false);
        var selected = Own(new GameObject("Selected hero control"));
        eventSystem.SetSelectedGameObject(selected);

        StartupInputGuard guard = inputGuard.BlockFor(0.5f);
        Assert.That(eventSystem.currentSelectedGameObject, Is.Null);
        Assert.That(eventSystem.sendNavigationEvents, Is.False);
        Assert.That(guard.GetComponent<Canvas>().sortingOrder, Is.GreaterThan(32765));
        Assert.That(guard.GetComponent<GraphicRaycaster>(), Is.Not.Null);
        Image surface = guard.GetComponentInChildren<Image>();
        Assert.That(surface.raycastTarget, Is.True);
        Assert.That(surface.color.a, Is.Zero, "The ready lobby must be visible while repeat input is blocked.");
        var pointer = new PointerEventData(eventSystem) { position = ScreenCenter };
        var hits = new List<RaycastResult>();
        guard.Raycast(pointer, hits);
        Assert.That(hits.Count, Is.EqualTo(1), "The guard must intercept the next pointer before its first render.");
        Assert.That(hits[0].gameObject, Is.SameAs(surface.gameObject));
        Assert.That(hits[0].module, Is.SameAs(guard));

        SendMouse(true);
        SendMouse(false);
        InvokeLateUpdate(guard);
        Assert.That(StartupInputGuard.Current, Is.SameAs(guard));

        SendMouse(true);
        Expire(guard);
        InvokeLateUpdate(guard);
        Assert.That(StartupInputGuard.Current, Is.SameAs(guard), "A held pointer must outlive the time limit.");
        SendMouse(false);
        InvokeLateUpdate(guard);
        Assert.That(StartupInputGuard.Current, Is.SameAs(guard), "The release frame must also remain guarded.");

        DrainIdleUpdates(guard);
        Assert.That(StartupInputGuard.Current, Is.Null);
        Assert.That(guard.gameObject.activeSelf, Is.False);
        Assert.That(eventSystem.sendNavigationEvents, Is.True);
        hits.Clear();
        guard.Raycast(pointer, hits);
        Assert.That(hits, Is.Empty, "The released guard must stop intercepting fresh lobby input.");
    }

    [Test]
    public void ASecondaryTouchAndItsReleaseFrameKeepTheLobbyGuarded()
    {
        Time.timeScale = 0f;
        touchscreen = InputSystem.AddDevice<Touchscreen>("Startup guard test touchscreen");
        StartupInputGuard guard = inputGuard.BlockFor(0.5f);
        SendTouch(1, UnityEngine.InputSystem.TouchPhase.Began);
        SendTouch(2, UnityEngine.InputSystem.TouchPhase.Began);
        SendTouch(1, UnityEngine.InputSystem.TouchPhase.Ended);
        UpdateInput();
        Expire(guard);

        InvokeLateUpdate(guard);
        Assert.That(StartupInputGuard.Current, Is.SameAs(guard),
            "Releasing the first finger must not uncover the lobby while another finger remains down.");
        SendTouch(2, UnityEngine.InputSystem.TouchPhase.Ended);
        InvokeLateUpdate(guard);
        Assert.That(StartupInputGuard.Current, Is.SameAs(guard));
        DrainIdleUpdates(guard);
        Assert.That(StartupInputGuard.Current, Is.Null);
    }

    [Test]
    public void GuardUsesAnUnscaledDeadlineAndPreservesAnAlreadyDisabledNavigationSetting()
    {
        Time.timeScale = 0f;
        eventSystem.sendNavigationEvents = false;
        double before = Time.realtimeSinceStartupAsDouble;

        StartupInputGuard guard = inputGuard.BlockFor(0.5f);
        double deadline = ReadDeadline(guard);

        Assert.That(deadline, Is.InRange(before + 0.5d, Time.realtimeSinceStartupAsDouble + 0.5d));
        Assert.That(inputGuard.BlockFor(0.1f), Is.SameAs(guard));
        Assert.That(ReadDeadline(guard), Is.GreaterThanOrEqualTo(deadline), "A repeated request must not shorten the guard.");
        Assert.That(inputGuard.BlockFor(2f), Is.SameAs(guard));
        Assert.That(ReadDeadline(guard), Is.GreaterThan(deadline));
        Expire(guard);
        UpdateInput();
        InvokeLateUpdate(guard);

        Assert.That(StartupInputGuard.Current, Is.Null);
        Assert.That(eventSystem.sendNavigationEvents, Is.False);
        Assert.That(Time.timeScale, Is.Zero);
    }

    static Vector2 ScreenCenter => new(Screen.width * 0.5f, Screen.height * 0.5f);

    void SendMouse(bool pressed)
    {
        MouseState state = new MouseState { position = ScreenCenter }.WithButton(MouseButton.Left, pressed);
        InputSystem.QueueStateEvent(mouse, state);
        UpdateInput();
    }

    void SendTouch(int id, UnityEngine.InputSystem.TouchPhase phase)
    {
        InputSystem.QueueStateEvent(touchscreen, new TouchState { touchId = id, phase = phase, position = ScreenCenter });
        UpdateInput();
    }

    GameObject Own(GameObject target) { owned.Add(target); return target; }

    static double ReadDeadline(StartupInputGuard guard) => (double)typeof(StartupInputGuard)
        .GetField("releaseAfter", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(guard);

    static void Expire(StartupInputGuard guard) => typeof(StartupInputGuard)
        .GetField("releaseAfter", BindingFlags.Instance | BindingFlags.NonPublic)
        .SetValue(guard, Time.realtimeSinceStartupAsDouble - 1d);

    static void InvokeLateUpdate(StartupInputGuard guard) => typeof(StartupInputGuard)
        .GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(guard, null);

    static void DrainIdleUpdates(StartupInputGuard guard)
    {
        for (int index = 0; index < 2 && StartupInputGuard.Current != null; index++)
        {
            UpdateInput();
            InvokeLateUpdate(guard);
        }
    }

    // The temporary focus settings above route synthetic input into the same
    // player update used by gameplay, even in an unfocused batch editor.
    static void UpdateInput() => InputSystem.Update();
#else
    [Test]
    public void InputSystemIntegrationRequiresTheProjectsInputSystemBackend() =>
        Assert.Ignore("Enable the project's Input System backend to run startup pointer integration checks.");
#endif
}
#endif
