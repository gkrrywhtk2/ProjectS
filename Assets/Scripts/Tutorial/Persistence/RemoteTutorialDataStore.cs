using System;
using System.Threading;
using System.Threading.Tasks;

[Serializable]
public sealed class RemoteTutorialCompleteRequest
{
    public string requestId;
    public string tutorialId = TutorialCatalog.Id;
    public int contentVersion = TutorialCatalog.Version;
}

[Serializable]
public class RemoteTutorialStartRequest
{
    public string requestId;
    public string runId = "";
    public int expectedRevision;
    public string tutorialId = TutorialCatalog.Id;
    public int contentVersion = TutorialCatalog.Version;
}

[Serializable]
public sealed class RemoteTutorialCheckpointRequest : RemoteTutorialStartRequest
{
    public TutorialCheckpoint checkpoint;
}

[Serializable]
public sealed class PendingTutorialCommand
{
    public string operation;
    public RemoteTutorialCheckpointRequest request;
}

public interface IRemoteTutorialDataStore
{
    Task<TutorialProgress> LoadTutorialAsync(CancellationToken token);
    Task<TutorialProgress> ExecuteTutorialAsync(PendingTutorialCommand command, CancellationToken token);
}

public sealed partial class RemotePlayerDataStore : IRemoteTutorialDataStore
{
    public Task<TutorialProgress> LoadTutorialAsync(CancellationToken token) =>
        SendAsync<TutorialProgress>("GET", "tutorial", null, token);
    public Task<TutorialProgress> ExecuteTutorialAsync(PendingTutorialCommand command, CancellationToken token)
    {
        if (command?.request == null || (command.operation != "start" && command.operation != "checkpoint" && command.operation != "complete"))
            throw new ArgumentException("A valid tutorial command is required.");
        object body = command.request;
        if (command.operation == "start") body = new RemoteTutorialStartRequest
        {
            requestId = command.request.requestId, runId = command.request.runId,
            expectedRevision = command.request.expectedRevision, tutorialId = command.request.tutorialId,
            contentVersion = command.request.contentVersion
        };
        // New runs report only completion. Keep the old payload available for older clients/tools.
        if (command.operation == "complete" && command.request.checkpoint == null) body = new RemoteTutorialCompleteRequest
        {
            requestId = command.request.requestId, tutorialId = command.request.tutorialId,
            contentVersion = command.request.contentVersion
        };
        return SendAsync<TutorialProgress>("POST", "tutorial/" + command.operation, body, token);
    }
}
