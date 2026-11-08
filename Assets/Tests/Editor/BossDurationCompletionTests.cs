#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BossDurationCompletionTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();

    [TearDown]
    public void TearDown()
    {
        foreach (Object value in created)
            if (value is GameObject root && root != null
                && root.TryGetComponent(out StageClearEffects effects))
            {
                effects.Stop();
                RectTransform visuals = (RectTransform)Get(effects, "effectRoot");
                if (visuals != null)
                    Object.DestroyImmediate(visuals.gameObject);
            }
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null)
                Object.DestroyImmediate(created[i]);
        created.Clear();
        Time.timeScale = 1f;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CompletionClockUsesTheHudClockEvenWhenAnInactiveLegacyClockWasCached(bool hasCachedLegacyClock)
    {
        GameTimeManager legacyClock = Create<GameTimeManager>();
        GameTimeManager hudClock = Create<GameTimeManager>();
        InGameTopSlider hud = Create<InGameTopSlider>();
        Set(hud, "gameTimeManager", hudClock);
        MonsterManager manager = Create<MonsterManager>();
        Set(manager, "inGameTopSlider", hud);
        Set(manager, "gameTimeManager", hasCachedLegacyClock ? legacyClock : null);

        Invoke(manager, "EnsureGameTimeManager");

        Assert.That(Get(manager, "gameTimeManager"), Is.SameAs(hudClock),
            "The end condition and countdown must use the same clock, including before the play UI is enabled.");
        Assert.That(legacyClock.gameObject.activeInHierarchy, Is.False);
    }

    [Test]
    public void CompletionCanResolveTheInactiveHudClockBeforeItsAwakeHasRun()
    {
        GameTimeManager legacyClock = Create<GameTimeManager>();
        InGameTopSlider hud = Create<InGameTopSlider>();
        GameTimeManager hudClock = hud.gameObject.AddComponent<GameTimeManager>();
        MonsterManager manager = Create<MonsterManager>();
        Set(manager, "inGameTopSlider", hud);
        Set(manager, "gameTimeManager", legacyClock);
        Assert.That(Get(hud, "gameTimeManager"), Is.Null);

        Invoke(manager, "EnsureGameTimeManager");

        Assert.That(Get(manager, "gameTimeManager"), Is.SameAs(hudClock),
            "The lobby initializes monster management while the gameplay HUD is still inactive.");
    }

    [Test]
    public void HudDurationEndsTheRunAndPresentsVictoryOnceWhileTheLegacyClockIsStopped()
    {
        GameStateManager state = Create<GameStateManager>();
        GameTimeManager legacyClock = Create<GameTimeManager>();
        GameTimeManager hudClock = Create<GameTimeManager>();
        InGameTopSlider hud = Create<InGameTopSlider>();
        Set(hud, "gameTimeManager", hudClock);
        MonsterManager manager = Create<MonsterManager>();
        Set(manager, "gameStateManager", state);
        Set(manager, "inGameTopSlider", hud);
        Set(manager, "gameTimeManager", legacyClock);

        StageSpawnProfile profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "playMode", StagePlayMode.TimedSurvival);
        Set(profile, "targetDurationSeconds", 180f);
        Set(profile, "endImmediatelyAtDuration", true);
        Set(profile, "recordStageClearProgress", false);
        Set(profile, "localOnlyResult", true);
        BossContentConfig content = Track(ScriptableObject.CreateInstance<BossContentConfig>());
        Set(content, "combatProfile", profile);
        Set(content, "durationSeconds", 180f);
        BossRunSession session = Create<BossRunSession>();
        Set(session, "content", content);
        Invoke(session, "SetPhase", BossRunPhase.Running);
        Set(manager, "bossRunSession", session);
        manager.ApplyStageSpawnProfile(profile);

        ResultManager result = Create<ResultManager>();
        StageClearEffects effects = result.gameObject.AddComponent<StageClearEffects>();
        Image badge = Child("Badge", result.transform).AddComponent<Image>();
        TMP_Text title = Child("Title", result.transform).AddComponent<TextMeshProUGUI>();
        Texture2D texture = Track(new Texture2D(2, 2));
        Sprite victory = Track(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f));
        Set(result, "gameStateManager", state);
        Set(result, "gameTimeManager", hudClock);
        Set(result, "resultBadgeImage", badge);
        Set(result, "victoryBadgeSprite", victory);
        Set(result, "resultTitleText", title);
        Set(result, "itemFrameRoot", Child("Reward Frames", result.transform).transform);
        Set(result, "stageClearEffects", effects);
        Set(manager, "resultManager", result);
        state.SetState(GameState.Playing);
        int clearTransitions = 0;
        int finishes = 0;
        state.StateChanged += next => clearTransitions += next == GameState.Clear ? 1 : 0;
        session.PhaseChanged += next => finishes += next == BossRunPhase.Finished ? 1 : 0;
        IEnumerator duration = (IEnumerator)Invoke(manager, "SpawnTimedLocalBossMonsters", profile);

        Set(hudClock, "elapsedSeconds", 179.99f);
        Assert.That(duration.MoveNext(), Is.True);
        Assert.That(state.IsClear, Is.False);
        Assert.That(result.gameObject.activeSelf, Is.False);

        Set(hudClock, "elapsedSeconds", 180f);
        Assert.That(duration.MoveNext(), Is.False);
        Assert.That(legacyClock.ElapsedSeconds, Is.Zero);
        Assert.That(state.IsClear, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Finished));
        Assert.That(result.gameObject.activeInHierarchy, Is.True);
        Assert.That(Get(result, "hasPresentedResult"), Is.True);
        Assert.That(badge.sprite, Is.SameAs(victory));
        string code = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale?.Identifier.Code;
        Assert.That(title.text, Is.EqualTo(code == "ko" ? "승리" : code == "ja" ? "勝利" : "VICTORY"));
        RectTransform effectRoot = (RectTransform)Get(effects, "effectRoot");
        Assert.That(effectRoot, Is.Not.Null);
        Assert.That(effectRoot.gameObject.activeInHierarchy, Is.True,
            "The normal victory effects must start after the timer stops combat.");
        Coroutine effectRoutine = (Coroutine)Get(effects, "playRoutine");

        Invoke(manager, "CompleteCurrentProfileClear", profile);
        result.ShowClearResult(profile, 0f, 0f);
        Assert.That(clearTransitions, Is.EqualTo(1));
        Assert.That(finishes, Is.EqualTo(1));
        Assert.That(Get(effects, "effectRoot"), Is.SameAs(effectRoot));
        Assert.That(Get(effects, "playRoutine"), Is.SameAs(effectRoutine),
            "A repeated finish request must not restart the victory animation.");
    }

    [Test]
    public void MainSceneSerializesTheSameClockForTheCountdownCompletionAndStartReset()
    {
        const string path = "Assets/Scenes/Main.unity";
        if (!File.Exists(path))
            Assert.Ignore("The isolated runtime test project does not include Main.unity.");
        string scene = File.ReadAllText(path);
        string monsterManager = ComponentBlock(scene, "MonsterManager");
        string hudId = ReferenceId(monsterManager, "inGameTopSlider");
        string hud = ObjectBlock(scene, hudId);
        string clockId = ReferenceId(hud, "gameTimeManager");
        Assert.That(clockId, Is.Not.EqualTo("0"), "The HUD needs an explicitly authored game clock.");
        Assert.That(ReferenceId(monsterManager, "gameTimeManager"), Is.EqualTo(clockId));
        Assert.That(ReferenceId(ComponentBlock(scene, "GameRuntimeResetter"), "gameTimeManager"),
            Is.EqualTo(clockId), "Starting a new run must reset the clock observed by the completion condition.");
    }

    T Create<T>() where T : Component
    {
        GameObject root = Track(new GameObject(typeof(T).Name));
        root.SetActive(false);
        return root.AddComponent<T>();
    }

    GameObject Child(string name, Transform parent)
    {
        GameObject child = new(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child;
    }

    T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    static string ComponentBlock(string scene, string className)
    {
        foreach (Match block in Regex.Matches(scene, @"^--- !u!\d+ &-?\d+\r?\n(?:(?!^--- !u!).)*",
            RegexOptions.Multiline | RegexOptions.Singleline))
            if (block.Value.Contains("m_EditorClassIdentifier: Assembly-CSharp::" + className + "\n"))
                return block.Value;
        Assert.Fail("Main scene component is missing: " + className);
        return null;
    }

    static string ObjectBlock(string scene, string id)
    {
        Match block = Regex.Match(scene, @"^--- !u!\d+ &" + Regex.Escape(id)
            + @"\r?\n(?:(?!^--- !u!).)*", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.That(block.Success, Is.True, "Main scene object is missing: " + id);
        return block.Value;
    }

    static string ReferenceId(string block, string name)
    {
        Match reference = Regex.Match(block, @"^  " + Regex.Escape(name) + @": \{fileID: (\d+)\}",
            RegexOptions.Multiline);
        Assert.That(reference.Success, Is.True, "Serialized reference is missing: " + name);
        return reference.Groups[1].Value;
    }

    static object Invoke(object target, string name, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(name, PrivateInstance);
        Assert.That(method, Is.Not.Null, name);
        return method.Invoke(target, arguments);
    }

    static void Set(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, PrivateInstance);
        Assert.That(field, Is.Not.Null, name);
        field.SetValue(target, value);
    }

    static object Get(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, PrivateInstance);
        Assert.That(field, Is.Not.Null, name);
        return field.GetValue(target);
    }
}
#endif
