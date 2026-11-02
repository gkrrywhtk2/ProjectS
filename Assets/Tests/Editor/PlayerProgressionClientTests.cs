#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class PlayerProgressionClientTests
{
    string directory;
    StageSpawnProfile profile;
    readonly List<GameObject> hosts = new();

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), "project-s-battle-client-" + Guid.NewGuid().ToString("N"));
        profile = ScriptableObject.CreateInstance<StageSpawnProfile>();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var host in hosts) if (host != null) UnityEngine.Object.DestroyImmediate(host);
        hosts.Clear();
        UnityEngine.Object.DestroyImmediate(profile);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    PlayerProgressionClient Client(FakeBattleServer server, bool initialized = true,
        Func<string> identity = null, Func<RemotePlayerProgressionResponse, Task> projection = null)
    {
        var host = new GameObject("Battle client regression test");
        hosts.Add(host);
        var client = host.AddComponent<PlayerProgressionClient>();
        client.ConfigureForTesting(server, "dev", server.PlayerId, directory, identity, projection, initialized);
        return client;
    }

    RemoteBattleCommandOutbox Outbox(string player = "player-a") => new(directory, "dev", player);

    [Test]
    public async Task LostStartAcknowledgementReplaysAndRefundsBeforeNextStart()
    {
        var server = new FakeBattleServer { LoseNextAction = "start" };
        var client = Client(server);
        Assert.ThrowsAsync<IOException>(async () => await client.StartAsync(profile));
        Assert.That(server.Energy, Is.EqualTo(25));
        Assert.That(server.StartMutationCount, Is.EqualTo(1));
        Assert.That(Outbox().Load(), Has.Count.EqualTo(1));

        await client.CancelPreparationAsync();
        Assert.That(server.Energy, Is.EqualTo(30));
        Assert.That(server.CancelMutationCount, Is.EqualTo(1));
        Assert.That(server.StartMutationCount, Is.EqualTo(1));
        Assert.That(client.ActiveRun, Is.Null);
        Assert.That(Outbox().Load(), Is.Empty);

        await client.StartAsync(profile);
        Assert.That(server.StartMutationCount, Is.EqualTo(2));
        Assert.That(server.Energy, Is.EqualTo(25));
        Assert.That(client.ActiveRun.status, Is.EqualTo("PREPARING"));
    }

    [Test]
    public async Task LostBeginAcknowledgementRecoversRunningBattleAsGiveUpWithoutRefundOrExp()
    {
        var server = new FakeBattleServer();
        var client = Client(server);
        await client.StartAsync(profile);
        server.LoseNextAction = "begin";
        Assert.ThrowsAsync<IOException>(async () => await client.BeginAsync());
        Assert.That(server.ActiveStatus, Is.EqualTo("RUNNING"));
        Assert.That(Outbox().Load(), Has.Count.EqualTo(1));

        await client.CancelPreparationAsync();
        Assert.That(server.LastFinishReason, Is.EqualTo("GiveUp"));
        Assert.That(server.TotalAwardedExp, Is.Zero);
        Assert.That(server.Energy, Is.EqualTo(25));
        Assert.That(server.CancelMutationCount, Is.Zero);
        Assert.That(server.SettleMutationCount, Is.EqualTo(1));
        Assert.That(client.ActiveRun, Is.Null);
        Assert.That(Outbox().Load(), Is.Empty);
    }

    [Test]
    public async Task LostSettleAcknowledgementSurvivesAppRestartAndAwardsExpExactlyOnce()
    {
        var server = new FakeBattleServer();
        var first = Client(server);
        await first.StartAsync(profile);
        await first.BeginAsync();
        server.LoseNextAction = "settle";
        Assert.ThrowsAsync<IOException>(async () => await first.SettleAsync(profile, ResultFinishReason.Clear, 400, 20, 1000, 0));
        Assert.That(server.TotalAwardedExp, Is.EqualTo(150));
        Assert.That(Outbox().Load(), Has.Count.EqualTo(1));
        UnityEngine.Object.DestroyImmediate(first.gameObject);

        var projectedReceipts = new HashSet<string>();
        var second = Client(server, false, projection: response =>
        {
            foreach (var receipt in response.pendingReceipts ?? Array.Empty<PlayerProgressionReceipt>())
                projectedReceipts.Add(receipt.receiptId);
            return Task.CompletedTask;
        });
        await second.EnsureInitializedAsync();
        Assert.That(server.TotalAwardedExp, Is.EqualTo(150));
        Assert.That(server.SettleMutationCount, Is.EqualTo(1));
        Assert.That(projectedReceipts, Has.Count.EqualTo(1));
        Assert.That(second.ActiveRun, Is.Null);
        Assert.That(Outbox().Load(), Is.Empty);

        await Client(server, false).EnsureInitializedAsync();
        Assert.That(server.TotalAwardedExp, Is.EqualTo(150));
        Assert.That(server.SettleMutationCount, Is.EqualTo(1));
    }

    [Test]
    public async Task LatePreviousAccountResponseCannotProjectIntoTheNewAccount()
    {
        string identity = "dev:player-a";
        int projectionsA = 0, projectionsB = 0;
        var serverA = new FakeBattleServer
        {
            DelayNextAction = "start", ReleaseResponse = new TaskCompletionSource<bool>()
        };
        var client = Client(serverA, identity: () => identity,
            projection: _ => { projectionsA++; return Task.CompletedTask; });
        Task<RemoteBattleRun> pendingA = client.StartAsync(profile);
        Assert.That(serverA.StartMutationCount, Is.EqualTo(1));
        identity = "dev:player-b";
        var serverB = new FakeBattleServer { PlayerId = "player-b" };
        client.ConfigureForTesting(serverB, "dev", serverB.PlayerId, directory, () => identity,
            _ => { projectionsB++; return Task.CompletedTask; });
        serverA.ReleaseResponse.SetResult(true);
        Assert.CatchAsync<OperationCanceledException>(async () => await pendingA);

        Assert.That(projectionsA, Is.Zero);
        Assert.That(projectionsB, Is.Zero);
        Assert.That(serverB.Energy, Is.EqualTo(30));
        Assert.That(Outbox("player-a").Load(), Has.Count.EqualTo(1));
        Assert.That(Outbox("player-b").Load(), Is.Empty);
        Assert.That(client.ActiveRun, Is.Null);
    }

    [Test]
    public async Task Retryable503KeepsTheDurableSettlementUntilTheSameRunSucceeds()
    {
        var server = new FakeBattleServer();
        var client = Client(server);
        await client.StartAsync(profile);
        await client.BeginAsync();
        server.RejectNextAction503 = "settle";
        var failure = Assert.ThrowsAsync<RemotePlayerApiException>(async () =>
            await client.SettleAsync(profile, ResultFinishReason.Clear, 400, 20, 1000, 0));
        Assert.That(failure.StatusCode, Is.EqualTo(503));
        Assert.That(Outbox().Load(), Has.Count.EqualTo(1));
        string requestId = Outbox().Load()[0].requestId;
        Assert.That(Guid.TryParse(requestId, out _), Is.True);
        Assert.That(server.TotalAwardedExp, Is.Zero);

        var receipt = await client.SettleAsync(profile, ResultFinishReason.Clear, 400, 20, 1000, 0);
        Assert.That(receipt.earnedExp, Is.EqualTo(150));
        Assert.That(server.TotalAwardedExp, Is.EqualTo(150));
        Assert.That(server.SettleMutationCount, Is.EqualTo(1));
        Assert.That(server.Requests.Where(x => x.action == "settle").Select(x => x.requestId),
            Is.EqualTo(new[] { requestId, requestId }));
        Assert.That(Outbox().Load(), Is.Empty);
    }

    [Test]
    public async Task RecoveredLevelUpIsAcknowledgedWithoutCreatingAProgressionPresentation()
    {
        var server = new FakeBattleServer();
        var first = Client(server);
        await first.StartAsync(profile);
        await first.BeginAsync();
        var receipt = await first.SettleAsync(profile, ResultFinishReason.Clear, 400, 20, 1000, 0);
        Assert.That(receipt.HasLevelUp, Is.True);
        UnityEngine.Object.DestroyImmediate(first.gameObject);

        var recovered = Client(server, initialized: false);
        await recovered.EnsureInitializedAsync();
        await recovered.AcknowledgePendingReceiptsAsync();

        Assert.That((await server.LoadPlayerProgressionAsync()).pendingReceipts, Is.Empty);
        Assert.That(server.SettleMutationCount, Is.EqualTo(1));
        Assert.That(server.TotalAwardedExp, Is.EqualTo(150));
        Assert.That(server.Requests.Count(request => request.action == "acknowledge"), Is.EqualTo(1));
        Assert.That(UnityEngine.Object.FindObjectsByType<PlayerProgressionPresentation>(FindObjectsInactive.Include,
            FindObjectsSortMode.None), Is.Empty);
        Assert.That(PlayerProgressionPresentation.IsPlaying, Is.False);
    }

    [Test]
    public async Task OnlineDevExpUsesAuthoritativeResponseAndNeverGrantsLocallyBeforeAcknowledgement()
    {
        var server = new FakeBattleServer { LoseNextAction = "dev-add-exp10" };
        int projectedExp = 0;
        var client = Client(server, projection: response =>
        { projectedExp = response.progression.exp; return Task.CompletedTask; });
        Assert.ThrowsAsync<IOException>(async () => await client.AddExp10ForTestAsync());
        Assert.That(projectedExp, Is.Zero);
        Assert.That(server.TotalAwardedExp, Is.EqualTo(10));
        Assert.That(Outbox().Load(), Has.Count.EqualTo(1));
        string request = Outbox().Load()[0].requestId;
        await client.EnsureInitializedAsync();
        Assert.That(projectedExp, Is.EqualTo(10));
        Assert.That(server.TotalAwardedExp, Is.EqualTo(10));
        Assert.That(server.Requests.Where(x => x.action == "dev-add-exp10").Select(x => x.requestId),
            Is.EqualTo(new[] { request, request }));
        Assert.That(Outbox().Load(), Is.Empty);
    }

    [Test]
    public void OnlineExpTestRejectsLiveBeforeAnyRequest()
    {
        var server = new FakeBattleServer();
        var client = Client(server);
        client.ConfigureForTesting(server, "live", server.PlayerId, directory,
            () => "live:" + server.PlayerId);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await client.AddExp10ForTestAsync());
        Assert.That(server.Requests, Is.Empty);
    }

    [Test]
    public async Task OnlineExpTestRejectsActiveBattleWithoutChangingProgression()
    {
        var server = new FakeBattleServer();
        var client = Client(server);
        await client.StartAsync(profile);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await client.AddExp10ForTestAsync());
        Assert.That(server.Requests.Count, Is.EqualTo(1));
        Assert.That(server.TotalAwardedExp, Is.Zero);
    }

    sealed class FakeBattleServer : IRemotePlayerProgressionDataStore
    {
        readonly Dictionary<string, RemoteBattleRun> runs = new();
        readonly Dictionary<string, PlayerProgressionReceipt> receipts = new();
        readonly HashSet<string> acknowledged = new();
        readonly HashSet<string> devExpRequests = new();
        string activeId;
        int version = 1;
        public string PlayerId = "player-a";
        public int Energy = 30;
        public int TotalAwardedExp;
        public int StartMutationCount, CancelMutationCount, SettleMutationCount;
        public string LoseNextAction, DelayNextAction, RejectNextAction503, LastFinishReason;
        public TaskCompletionSource<bool> ReleaseResponse;
        public readonly List<RemoteBattleRunRequest> Requests = new();
        public string ActiveStatus => activeId != null ? runs[activeId].status : null;

        public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Response());

        public async Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
            CancellationToken cancellationToken = default)
        {
            if (!Guid.TryParse(request.requestId, out _)) throw new RemotePlayerApiException(422, "BATTLE_REQUEST_INVALID", "");
            Requests.Add(Clone(request));
            if (RejectNextAction503 == request.action)
            {
                RejectNextAction503 = null;
                throw new RemotePlayerApiException(503, "PROGRESSION_CONFLICT", "");
            }
            RemoteBattleRun responseRun = null;
            PlayerProgressionReceipt receipt = null;
            bool replayed = false;
            if (request.action == "start")
            {
                if (!runs.TryGetValue(request.requestId, out responseRun))
                {
                    responseRun = new RemoteBattleRun
                    {
                        runId = request.requestId, contentId = request.contentId,
                        stageNumber = request.stageNumber, stageLevel = request.stageLevel,
                        status = "PREPARING", durationSeconds = 400, totalWaves = 20, costType = "energy", costAmount = 5
                    };
                    runs.Add(responseRun.runId, responseRun);
                    activeId = responseRun.runId;
                    Energy -= 5;
                    StartMutationCount++;
                    version++;
                }
                else replayed = true;
            }
            else if (request.action == "dev-add-exp10")
            {
                replayed = !devExpRequests.Add(request.requestId);
                if (!replayed) { TotalAwardedExp += 10; version++; }
            }
            else if (request.action == "acknowledge")
            {
                foreach (string id in request.receiptIds) acknowledged.Add(id);
            }
            else
            {
                if (!runs.TryGetValue(request.runId, out responseRun))
                    throw new RemotePlayerApiException(404, "BATTLE_RUN_INVALID", "");
                if (request.action == "begin")
                {
                    replayed = responseRun.status != "PREPARING";
                    if (!replayed) responseRun.status = "RUNNING";
                }
                else if (request.action == "cancel")
                {
                    replayed = responseRun.status == "CANCELLED";
                    if (!replayed)
                    {
                        if (responseRun.status != "PREPARING") throw new RemotePlayerApiException(409, "BATTLE_RUN_NOT_PREPARING", "");
                        responseRun.status = "CANCELLED";
                        Energy += 5;
                        CancelMutationCount++;
                        version++;
                        activeId = null;
                    }
                }
                else if (request.action == "settle")
                {
                    if (receipts.TryGetValue(request.runId, out receipt)) replayed = true;
                    else
                    {
                        if (responseRun.status != "RUNNING") throw new RemotePlayerApiException(409, "BATTLE_RUN_NOT_ACTIVE", "");
                        int awarded = request.finishReason == "Clear" ? 150 : 0;
                        receipt = new PlayerProgressionReceipt
                        {
                            receiptId = request.runId, runId = request.runId, contentId = responseRun.contentId,
                            earnedExp = awarded, appliedExp = awarded, beforeLevel = 1,
                            afterLevel = awarded > 0 ? 2 : 1, afterExp = awarded > 0 ? 50 : 0
                        };
                        receipts.Add(request.runId, receipt);
                        TotalAwardedExp += awarded;
                        SettleMutationCount++;
                        LastFinishReason = request.finishReason;
                        responseRun.status = "SETTLED";
                        activeId = null;
                        version++;
                    }
                }
                else throw new RemotePlayerApiException(422, "BATTLE_ACTION_INVALID", "");
            }
            var result = Response();
            result.run = Clone(responseRun);
            result.receipt = Clone(receipt);
            result.replayed = replayed;
            if (DelayNextAction == request.action)
            {
                DelayNextAction = null;
                await ReleaseResponse.Task;
            }
            if (LoseNextAction == request.action)
            {
                LoseNextAction = null;
                throw new IOException("The server committed the command, but its response was lost.");
            }
            return result;
        }

        RemotePlayerProgressionResponse Response() => new()
        {
            run = activeId != null ? Clone(runs[activeId]) : null,
            progression = new RemotePlayerProgressionState { version = version, level = 1, exp = TotalAwardedExp },
            pendingReceipts = receipts.Where(pair => !acknowledged.Contains(pair.Key)).Select(pair => Clone(pair.Value)).ToArray(),
            snapshot = new RemoteEconomySnapshotResponse
            {
                profileState = new RemotePlayerState
                {
                    playerId = PlayerId, profile = new RemotePlayerProfile { progressionVersion = version }
                },
                resources = new RemoteResourceState { energy = Energy }
            }
        };

        static T Clone<T>(T value) where T : class
            => value == null ? null : JsonUtility.FromJson<T>(JsonUtility.ToJson(value));
    }
}
#endif
