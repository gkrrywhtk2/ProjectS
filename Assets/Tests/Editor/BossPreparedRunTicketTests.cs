#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class BossPreparedRunTicketTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> created = new();
    BackendSessionState previousState;
    RemoteGuestBootstrapResult previousHandshake;
    BossRunSession session;
    BossRankingClient client;
    BossSeasonResponse season;
    string playerId;

    [SetUp]
    public void SetUp()
    {
        previousState = BackendSession.State;
        previousHandshake = BackendSession.HandshakeResult;
        playerId = Guid.NewGuid().ToString("D");
        SetIdentity(playerId);
        StageSpawnProfile profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "playMode", StagePlayMode.TimedSurvival);
        Set(profile, "targetDurationSeconds", 180f);
        Set(profile, "endImmediatelyAtDuration", true);
        Set(profile, "recordStageClearProgress", false);
        Set(profile, "localOnlyResult", true);
        BossContentConfig content = Track(ScriptableObject.CreateInstance<BossContentConfig>());
        Set(content, "contentId", "prepared-content");
        Set(content, "durationSeconds", 180f);
        Set(content, "bossData", Track(ScriptableObject.CreateInstance<MonsterData>()));
        Set(content, "combatProfile", profile);
        session = Create<BossRunSession>();
        Set(session, "content", content);
        session.ConfigureSeason("prepared-season", "dev", playerId);
        session.OpenPreview();
        Assert.That(session.TryPrepareRun(), Is.True);
        Assert.That(session.AuthorizeRun(new BossRunStartResponse { seasonId = "prepared-season",
            contentId = "prepared-content", runId = Guid.NewGuid().ToString("D"), serverNow = 1000, endsAt = 10000 }), Is.True);
        client = session.gameObject.AddComponent<BossRankingClient>();
        ProjectSBackendSettings settings = Track(ScriptableObject.CreateInstance<ProjectSBackendSettings>());
        Set(settings, "clientBuild", 100);
        Set(client, "settings", settings);
        client.Initialize(session);
        season = new BossSeasonResponse { seasonId = "prepared-season", contentId = "prepared-content", sequence = 1,
            version = 1, status = "ACTIVE", startsAt = 900, endsAt = 10000, serverNow = 1000,
            durationSeconds = 180, minimumClientBuild = 100, rewardTiers = new[] { new BossRewardTierResponse() } };
        SetAuto(client, "CurrentSeason", season);
        Set(client, "synchronizedIdentity", "dev." + playerId);
        Set(client, "runOwnerIdentity", "dev." + playerId);
        Set(client, "synchronizedAt", Time.realtimeSinceStartupAsDouble);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        created.Clear();
        SetStatic("state", previousState);
        SetStatic("handshakeResult", previousHandshake);
        Time.timeScale = 1f;
    }

    [Test]
    public void SameAccountEnvironmentAndSeasonRefreshPreservesThePreparedTicket()
    {
        string runId = session.RunId;
        session.ConfigureSeason("prepared-season", "dev", playerId);

        Assert.That(session.HasPreparedRunAuthorization, Is.True);
        Assert.That(session.RunId, Is.EqualTo(runId));
        Assert.That(client.CanBeginPreparedRun, Is.True);
    }

    [Test]
    public void RealBackgroundSeasonApplicationKeepsAnAuthorizedPreparingRun()
    {
        string runId = session.RunId;
        season.version = 2;
        season.serverNow = 1060;
        typeof(BossRankingClient).GetMethod("ApplySeason", PrivateInstance)
            .Invoke(client, new object[] { season, "dev." + playerId, (double?)Time.realtimeSinceStartupAsDouble });

        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Preparing));
        Assert.That(session.HasPreparedRunAuthorization, Is.True);
        Assert.That(session.RunId, Is.EqualTo(runId));
        Assert.That(client.CanBeginPreparedRun, Is.True);
    }

    [TestCase("other-season", "dev", false)]
    [TestCase("prepared-season", "live", false)]
    [TestCase("prepared-season", "dev", true)]
    public void AChangedSeasonEnvironmentOrAccountInvalidatesAuthorization(string nextSeason, string environment, bool changePlayer)
    {
        session.ConfigureSeason(nextSeason, environment, changePlayer ? Guid.NewGuid().ToString("D") : playerId);

        Assert.That(session.HasPreparedRunAuthorization, Is.False);
        Assert.That(client.CanBeginPreparedRun, Is.False);
    }

    [Test]
    public void LongStartingChoicesUseTheServerClockWithoutThePreviewFreshnessDeadlineOrAnotherRequest()
    {
        Set(client, "synchronizedAt", Time.realtimeSinceStartupAsDouble - 120d);
        Assert.That(client.HasSeason, Is.False, "The preview snapshot has passed its 90-second freshness policy.");
        Assert.That(Get(client, "store"), Is.Null);

        Assert.That(client.CanBeginPreparedRun, Is.True);
        Assert.That(client.CanBeginPreparedRun, Is.True);

        Assert.That(Get(client, "store"), Is.Null, "Validating prepared choices must never create a remote store or issue HTTP.");
    }

    [TestCase(191, true)]
    [TestCase(189, false)]
    [TestCase(0, false)]
    [TestCase(-1, false)]
    public void StartingRequiresTheWholeCombatDurationAndTenSecondsBeforeSeasonEnd(int remainingSeconds, bool allowed)
    {
        season.endsAt = season.serverNow + remainingSeconds;

        Assert.That(client.CanBeginPreparedRun, Is.EqualTo(allowed));
    }

    [TestCase("PLANNED")]
    [TestCase("CLOSED")]
    [TestCase("SETTLING")]
    public void SeasonMustStillBeActiveAfterAllChoices(string status)
    {
        season.status = status;
        Assert.That(client.CanBeginPreparedRun, Is.False);
    }

    [TestCase("season")]
    [TestCase("content")]
    [TestCase("duration")]
    [TestCase("build")]
    [TestCase("notStarted")]
    public void SeasonAndClientCompatibilityAreRecheckedLocallyAfterAllChoices(string change)
    {
        switch (change)
        {
            case "season": season.seasonId = "next-season"; break;
            case "content": season.contentId = "new-content"; break;
            case "duration": season.durationSeconds = 300; break;
            case "build": season.minimumClientBuild = 101; break;
            case "notStarted": season.startsAt = 2000; break;
        }
        Assert.That(client.CanBeginPreparedRun, Is.False);
    }

    [Test]
    public void SwitchingAccountsDuringChoicesDoesNotStartThePreviousAccountsTicket()
    {
        SetIdentity(Guid.NewGuid().ToString("D"));
        Assert.That(client.CanBeginPreparedRun, Is.False);
    }

    [Test]
    public void ASeasonSnapshotFromAnotherIdentityCannotValidateTheTicket()
    {
        Set(client, "synchronizedIdentity", "dev.someone-else");
        Assert.That(client.CanBeginPreparedRun, Is.False);
    }

    [TestCase("run")]
    [TestCase("runSeason")]
    [TestCase("owner")]
    public void MissingOrUnrelatedPreparedTicketStateCannotBegin(string missing)
    {
        if (missing == "run") SetAuto(session, "RunId", null);
        else if (missing == "runSeason") SetAuto(session, "RunSeasonId", "another-season");
        else Set(client, "runOwnerIdentity", "dev.someone-else");
        Assert.That(client.CanBeginPreparedRun, Is.False);
    }

    [Test]
    public void CancelingPreparationInvalidatesThePreparedTicket()
    {
        session.ResetToIdle();
        Assert.That(session.HasPreparedRunAuthorization, Is.False);
        Assert.That(client.CanBeginPreparedRun, Is.False);
    }

    [Test]
    public void ThePreparedTicketCanStartOnlyOnceAndCannotBeReusedAfterRunning()
    {
        Create<GameStateManager>(true);
        Assert.That(client.CanBeginPreparedRun, Is.True);

        Assert.That(session.TryBeginRun(), Is.True);

        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Running));
        Assert.That(session.HasPreparedRunAuthorization, Is.False);
        Assert.That(client.CanBeginPreparedRun, Is.False);
        Assert.That(session.TryBeginRun(), Is.False);
    }

    T Create<T>(bool active = false) where T : Component
    {
        GameObject root = Track(new GameObject(typeof(T).Name));
        root.SetActive(active);
        return root.AddComponent<T>();
    }
    T Track<T>(T value) where T : UnityEngine.Object { created.Add(value); return value; }
    static object Get(object target, string field) => target.GetType().GetField(field, PrivateInstance).GetValue(target);
    static void Set(object target, string field, object value) => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
    static void SetAuto(object target, string property, object value) => Set(target, "<" + property + ">k__BackingField", value);
    static void SetStatic(string field, object value) => typeof(BackendSession).GetField(field, PrivateStatic).SetValue(null, value);
    static void SetIdentity(string id)
    {
        SetStatic("state", BackendSessionState.Ready);
        SetStatic("handshakeResult", new RemoteGuestBootstrapResult(new RemotePlayerBootstrapResponse
            { state = new RemotePlayerState { playerId = id } }, new RemoteEconomySnapshotResponse(),
            new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, false, true)));
    }
}
#endif
