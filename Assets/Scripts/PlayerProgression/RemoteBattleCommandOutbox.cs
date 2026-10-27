using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>Unacknowledged commands only; this is not a local progression cache.</summary>
public sealed class RemoteBattleCommandOutbox
{
    [Serializable]
    sealed class Envelope
    {
        public string scope;
        public List<RemoteBattleRunRequest> commands = new();
    }

    readonly string path;
    readonly string scope;

    public RemoteBattleCommandOutbox(string directory, string environment, string playerId)
    {
        if (string.IsNullOrWhiteSpace(environment) || string.IsNullOrWhiteSpace(playerId))
            throw new ArgumentException("Battle recovery requires an environment and player identity.");
        scope = environment + ":" + playerId;
        using SHA256 hash = SHA256.Create();
        string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(scope))).Replace("-", "");
        path = Path.Combine(directory, key + ".json");
    }

    public IReadOnlyList<RemoteBattleRunRequest> Load()
    {
        if (!File.Exists(path)) return Array.Empty<RemoteBattleRunRequest>();
        if (new FileInfo(path).Length > 131072) throw new InvalidDataException("Battle command recovery file is too large.");
        Envelope envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
        if (envelope == null || envelope.scope != scope || envelope.commands == null || envelope.commands.Count > 64)
            throw new InvalidDataException("Battle command recovery scope is invalid.");
        HashSet<string> requests = new(StringComparer.Ordinal);
        foreach (RemoteBattleRunRequest request in envelope.commands)
            if (request == null || string.IsNullOrWhiteSpace(request.requestId) || string.IsNullOrWhiteSpace(request.action)
                || !requests.Add(request.requestId))
                throw new InvalidDataException("Battle command recovery contains an invalid request.");
        return envelope.commands;
    }

    public void ClearForAccountReset()
    {
        if (File.Exists(path)) File.Delete(path);
    }

    public void Enqueue(RemoteBattleRunRequest request)
    {
        PlayerAccountReset.ThrowIfBlocked();
        List<RemoteBattleRunRequest> commands = new(Load());
        foreach (var pending in commands)
            if (pending.requestId == request.requestId) return;
        commands.Add(request);
        Save(commands);
    }

    public void Remove(string requestId)
    {
        PlayerAccountReset.ThrowIfBlocked();
        List<RemoteBattleRunRequest> commands = new(Load());
        commands.RemoveAll(x => x.requestId == requestId);
        Save(commands);
    }

    void Save(List<RemoteBattleRunRequest> commands)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { scope = scope, commands = commands }));
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
