using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// One unacknowledged command, never a player snapshot. Wave commits are serialized.
public sealed class TutorialCommandOutbox
{
    [Serializable] sealed class Envelope { public string scope; public PendingTutorialCommand command; }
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
        var value = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
        if (value?.scope != scope || value.command?.request == null || !Guid.TryParse(value.command.request.requestId, out _))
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
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { scope = scope, command = command }));
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public void Clear() { if (File.Exists(path)) File.Delete(path); }
}
