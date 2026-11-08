using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Only the final completion command is durable. Intermediate waves stay in memory.
// Legacy start/checkpoint envelopes can still be read and discarded during migration.
public sealed class TutorialCommandOutbox
{
    [Serializable] sealed class Envelope { public string scope; public PendingTutorialCommand command; }
    [Serializable] sealed class Header { public int version; public string scope; }
    [Serializable] sealed class CompletionEnvelope
    {
        public int version = 2;
        public string scope;
        public RemoteTutorialCompleteRequest completion;
    }
    readonly string path, scope;
    public TutorialCommandOutbox(string directory, string environment, string playerId)
    {
        if (string.IsNullOrWhiteSpace(environment) || string.IsNullOrWhiteSpace(playerId))
            throw new ArgumentException("Tutorial recovery requires an account scope.");
        scope = environment + ":" + playerId;
        using var hash = SHA256.Create();
        string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(scope))).Replace("-", "");
        path = Path.Combine(directory, key + ".json");
    }
    public PendingTutorialCommand Load()
    {
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > 16384) throw new InvalidDataException("Tutorial outbox exceeds its size limit.");
        string json = File.ReadAllText(path);
        var header = JsonUtility.FromJson<Header>(json);
        if (header?.scope != scope) throw new InvalidDataException("Invalid tutorial command scope.");
        if (header.version == 2)
        {
            var completion = JsonUtility.FromJson<CompletionEnvelope>(json)?.completion;
            if (completion == null || !Guid.TryParse(completion.requestId, out _))
                throw new InvalidDataException("Invalid tutorial completion identity.");
            return new PendingTutorialCommand { operation = "complete", request = new RemoteTutorialCheckpointRequest
            {
                requestId = completion.requestId, tutorialId = completion.tutorialId, contentVersion = completion.contentVersion
            } };
        }
        var value = header.version == 0 ? JsonUtility.FromJson<Envelope>(json) : null;
        if (value?.command?.request == null || !Guid.TryParse(value.command.request.requestId, out _))
            throw new InvalidDataException("Invalid tutorial command scope or identity.");
        return value.command;
    }
    public void Save(PendingTutorialCommand command)
    {
        PlayerAccountReset.ThrowIfBlocked();
        var current = Load();
        if (current != null && JsonUtility.ToJson(current) != JsonUtility.ToJson(command))
            throw new InvalidOperationException("Resolve the pending tutorial command before replacing it.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            // Unity's inline object serializer materializes null checkpoint objects. A
            // completion-only envelope keeps wave/choice/EXP fields out of the file entirely.
            string json = command.operation == "complete" && command.request.checkpoint == null
                ? JsonUtility.ToJson(new CompletionEnvelope { scope = scope, completion = new RemoteTutorialCompleteRequest
                    {
                        requestId = command.request.requestId, tutorialId = command.request.tutorialId,
                        contentVersion = command.request.contentVersion
                    } })
                : JsonUtility.ToJson(new Envelope { scope = scope, command = command });
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public void Clear() { if (File.Exists(path)) File.Delete(path); }
}
