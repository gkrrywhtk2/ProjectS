#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class PlayerBattleRecoveryTests
{
    const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    string directory;
    readonly List<Object> created = new();

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), "project-s-battle-recovery-" + Guid.NewGuid().ToString("N"));
        BattleWaveProgress.Reset(null);
    }

    [TearDown]
    public void TearDown()
    {
        BattleWaveProgress.Reset(null);
        for (int index = created.Count - 1; index >= 0; index--)
            if (created[index] != null) Object.DestroyImmediate(created[index]);
        created.Clear();
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [Test]
    public void OutboxSeparatesBothEnvironmentAndPlayer()
    {
        RemoteBattleCommandOutbox first = Outbox();
        RemoteBattleCommandOutbox otherPlayer = Outbox(player: "player-b");
        RemoteBattleCommandOutbox live = Outbox(environment: "live");
        RemoteBattleRunRequest command = Request("start");
        first.Enqueue(command);
        Assert.That(otherPlayer.Load(), Is.Empty);
        Assert.That(live.Load(), Is.Empty);
        otherPlayer.Enqueue(Request("begin"));
        live.Enqueue(Request("cancel"));
        first.Remove(command.requestId);
        Assert.That(Outbox().Load(), Is.Empty);
        Assert.That(otherPlayer.Load().Single().action, Is.EqualTo("begin"));
        Assert.That(live.Load().Single().action, Is.EqualTo("cancel"));
        Assert.That(Directory.GetFiles(directory, "*.json"), Has.Length.EqualTo(3));
    }

    [Test]
    public void OutboxReopensTheExactOriginalPayloadAndDeduplicatesRetries()
    {
        RemoteBattleCommandOutbox box = Outbox();
        RemoteBattleRunRequest original = Request("settle");
        original.completedWaves = 7;
        original.elapsedSeconds = 180;
        original.finishReason = "Defeat";
        box.Enqueue(original);
        original.completedWaves = 99;
        box.Enqueue(original);
        RemoteBattleRunRequest loaded = Outbox().Load().Single();
        Assert.That(loaded.completedWaves, Is.EqualTo(7), "Retry enqueue cannot overwrite the durable first payload.");
        Assert.That(loaded.elapsedSeconds, Is.EqualTo(180));
        Assert.That(loaded.finishReason, Is.EqualTo("Defeat"));
        Assert.That(loaded.requestId, Is.EqualTo(original.requestId));
        Assert.That(loaded.runId, Is.EqualTo(original.runId));
        box.Remove(original.requestId);
        box.Remove(original.requestId);
        Assert.That(Outbox().Load(), Is.Empty);
        Assert.That(Directory.GetFiles(directory, "*.tmp"), Is.Empty);
    }

    [Test]
    public void InterruptedTemporaryWriteCannotReplaceTheLastCommittedReplayFile()
    {
        RemoteBattleCommandOutbox box = Outbox();
        RemoteBattleRunRequest first = Request("start");
        RemoteBattleRunRequest second = Request("begin");
        box.Enqueue(first);
        box.Enqueue(second); // Exercise atomic replacement of an existing file.
        string committed = Directory.GetFiles(directory, "*.json").Single();
        string interrupted = committed + ".interrupted.tmp";
        File.WriteAllText(interrupted, "{truncated");
        Assert.That(Outbox().Load().Select(x => x.requestId), Is.EqualTo(new[] { first.requestId, second.requestId }));
        box.Remove(first.requestId);
        Assert.That(Outbox().Load().Single().requestId, Is.EqualTo(second.requestId));
        File.Delete(interrupted);
        Assert.That(Directory.GetFiles(directory, "*.tmp"), Is.Empty);
    }

    [TestCase("{\"scope\":\"dev:wrong-player\",\"commands\":[]}")]
    [TestCase("{\"scope\":\"dev:player-a\",\"commands\":[null]}")]
    [TestCase("{\"scope\":\"dev:player-a\",\"commands\":[{\"requestId\":\"x\",\"action\":\"\"}]}")]
    [TestCase("{\"scope\":\"dev:player-a\",\"commands\":[{\"requestId\":\"x\",\"action\":\"start\"},{\"requestId\":\"x\",\"action\":\"begin\"}]}")]
    public void RecoveryRejectsForeignScopeOrInvalidAndDuplicateCommands(string invalid)
    {
        RemoteBattleCommandOutbox box = Outbox();
        box.Enqueue(Request("start"));
        File.WriteAllText(Directory.GetFiles(directory, "*.json").Single(), invalid);
        Assert.Throws<InvalidDataException>(() => box.Load());
    }

    [Test]
    public void UnityNormalizesANullCommandListToAnEmptyRecoveryQueue()
    {
        RemoteBattleCommandOutbox box = Outbox();
        box.Enqueue(Request("start"));
        File.WriteAllText(Directory.GetFiles(directory, "*.json").Single(),
            "{\"scope\":\"dev:player-a\",\"commands\":null}");
        Assert.That(box.Load(), Is.Empty);
    }

    [Test]
    public void RecoveryRejectsOversizedFilesAndCommandLists()
    {
        RemoteBattleCommandOutbox box = Outbox();
        box.Enqueue(Request("start"));
        string file = Directory.GetFiles(directory, "*.json").Single();
        File.WriteAllText(file, new string(' ', 131073));
        Assert.Throws<InvalidDataException>(() => box.Load());
        string[] commands = Enumerable.Range(0, 65).Select(index =>
            "{\"requestId\":\"" + index + "\",\"action\":\"start\"}").ToArray();
        File.WriteAllText(file, "{\"scope\":\"dev:player-a\",\"commands\":[" + string.Join(",", commands) + "]}");
        Assert.Throws<InvalidDataException>(() => box.Load());
    }

    [Test]
    public void MutationRequestIdsAreDeterministicUUIDsAndSeparateActionsAndRuns()
    {
        string run = Guid.NewGuid().ToString("D");
        string settle = PlayerProgressionClient.RequestId("settle", run);
        Assert.That(Guid.TryParseExact(settle, "N", out _), Is.True);
        Assert.That(settle, Is.EqualTo(PlayerProgressionClient.RequestId("settle", run)));
        Assert.That(settle, Is.Not.EqualTo(PlayerProgressionClient.RequestId("ack", run)));
        Assert.That(settle, Is.Not.EqualTo(PlayerProgressionClient.RequestId("settle", Guid.NewGuid().ToString("D"))));
    }

    [Test]
    public void ElapsedOrStartedWavesAreNotCompletedUntilSpawningClosesAndAllMonstersDie()
    {
        ConfigureWaves();
        Assert.That(BattleWaveProgress.GetCompletedWaves(400), Is.Zero);
        BattleWaveProgress.BeginWave(1);
        Monster_Health monster = Monster();
        BattleWaveProgress.RecordSpawn(monster.gameObject);
        Assert.That(BattleWaveProgress.GetCompletedWaves(400), Is.Zero);
        BattleWaveProgress.CompleteSpawningWave(1);
        Assert.That(BattleWaveProgress.GetCompletedWaves(20), Is.Zero);
        Die(monster);
        Assert.That(BattleWaveProgress.GetCompletedWaves(19.99f), Is.Zero);
        Assert.That(BattleWaveProgress.GetCompletedWaves(20), Is.EqualTo(1));
        Assert.That(BattleWaveProgress.GetCompletedWaves(400), Is.EqualTo(1), "Never-spawned later waves cannot count as kills.");
        Die(monster);
        Assert.That(BattleWaveProgress.GetCompletedWaves(20), Is.EqualTo(1));
    }

    [Test]
    public void EmptyClosedWavesCountAtTheirTimeBoundaryAndResetDropsOldEvents()
    {
        StageSpawnProfile profile = ConfigureWaves();
        BattleWaveProgress.BeginWave(1);
        BattleWaveProgress.CompleteSpawningWave(1);
        Assert.That(BattleWaveProgress.GetCompletedWaves(20), Is.EqualTo(1));
        BattleWaveProgress.BeginWave(2);
        Monster_Health old = Monster();
        BattleWaveProgress.RecordSpawn(old.gameObject);
        BattleWaveProgress.CompleteSpawningWave(2);
        BattleWaveProgress.Reset(profile);
        Die(old);
        Assert.That(BattleWaveProgress.GetCompletedWaves(400), Is.Zero);
    }

    [Test]
    public void SplitDescendantsKeepTheirParentsWaveAfterTheSpawnerAdvances()
    {
        ConfigureWaves();
        BattleWaveProgress.BeginWave(1);
        Monster_Health parent = Monster();
        BattleWaveProgress.RecordSpawn(parent.gameObject);
        BattleWaveProgress.CompleteSpawningWave(1);
        BattleWaveProgress.BeginWave(2);
        BattleWaveProgress.CompleteSpawningWave(2);
        Monster_Health child = Monster();
        // Death traits spawn descendants before the parent's Died event.
        using (BattleWaveProgress.InheritWave(parent))
            BattleWaveProgress.RecordSpawn(child.gameObject);
        Die(parent);
        Assert.That(BattleWaveProgress.GetCompletedWaves(20), Is.Zero);
        Assert.That(BattleWaveProgress.GetCompletedWaves(40), Is.EqualTo(1)); // Empty wave 2 only.
        Die(child);
        Assert.That(BattleWaveProgress.GetCompletedWaves(20), Is.EqualTo(1));
        Assert.That(BattleWaveProgress.GetCompletedWaves(40), Is.EqualTo(2));
    }

    [Test]
    public void DisposingSplitScopeRestoresCurrentWaveForUnrelatedSpawns()
    {
        ConfigureWaves();
        BattleWaveProgress.BeginWave(1);
        Monster_Health parent = Monster();
        BattleWaveProgress.RecordSpawn(parent.gameObject);
        BattleWaveProgress.CompleteSpawningWave(1);
        BattleWaveProgress.BeginWave(2);
        Monster_Health child = Monster();
        using (BattleWaveProgress.InheritWave(parent)) BattleWaveProgress.RecordSpawn(child.gameObject);
        Monster_Health unrelated = Monster();
        BattleWaveProgress.RecordSpawn(unrelated.gameObject);
        BattleWaveProgress.CompleteSpawningWave(2);
        Die(parent);
        Die(child);
        Assert.That(BattleWaveProgress.GetCompletedWaves(40), Is.EqualTo(1));
        Die(unrelated);
        Assert.That(BattleWaveProgress.GetCompletedWaves(40), Is.EqualTo(2));
    }

    RemoteBattleCommandOutbox Outbox(string environment = "dev", string player = "player-a") => new(directory, environment, player);
    static RemoteBattleRunRequest Request(string action) => new()
    {
        action = action, requestId = Guid.NewGuid().ToString("N"), runId = Guid.NewGuid().ToString("D"),
        contentId = "main_stage", stageNumber = 1, stageLevel = 1
    };

    StageSpawnProfile ConfigureWaves()
    {
        StageSpawnProfile profile = ScriptableObject.CreateInstance<StageSpawnProfile>();
        created.Add(profile);
        Set(profile, "playMode", StagePlayMode.WaveSurvival);
        Set(profile, "waveDurationSeconds", 20f);
        Set(profile, "targetWaveCount", 3);
        BattleWaveProgress.Reset(profile);
        return profile;
    }

    Monster_Health Monster()
    {
        GameObject root = new("Wave accounting test monster");
        created.Add(root);
        Monster_Health monster = root.AddComponent<Monster_Health>();
        monster.Initialize(null, 10f);
        return monster;
    }

    static void Die(Monster_Health monster) => typeof(Monster_Health).GetMethod("Die", PrivateInstance).Invoke(monster, null);
    static void Set(object target, string field, object value) => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
}
#endif
