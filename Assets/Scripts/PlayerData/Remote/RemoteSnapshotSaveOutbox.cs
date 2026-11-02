using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
sealed class StoredRemoteSnapshotSave
{
    public int schemaVersion;
    public string environment;
    public string playerId;
    public RemotePlayerSnapshotSaveRequest request;
}

public sealed class PendingRemoteSnapshotSave
{
    public string RequestId => Request.requestId;
    public RemotePlayerSnapshotSaveRequest Request { get; }
    internal string Path { get; }

    internal PendingRemoteSnapshotSave(string path, RemotePlayerSnapshotSaveRequest request)
    {
        Path = path;
        Request = request;
    }
}

/// <summary>
/// A request is fully written to disk before it reaches /save-all. Each
/// request gets its own atomically renamed file so an acknowledgement and a
/// following save can coexist across an app termination.
/// </summary>
public sealed class RemoteSnapshotSaveOutbox
{
    const long MaximumEnvelopeBytes = 8 * 1024 * 1024;
    readonly string rootDirectory;
    readonly string environment;

    public RemoteSnapshotSaveOutbox()
        : this(ProjectSBackendSettings.LoadFromResources()?.Environment
            ?? throw new InvalidOperationException("Backend settings are required for snapshot recovery."),
            System.IO.Path.Combine(Application.persistentDataPath, "ProjectS", "snapshot-outbox"))
    {
    }

    public RemoteSnapshotSaveOutbox(string rootDirectory)
        : this("dev", rootDirectory)
    {
    }

    public RemoteSnapshotSaveOutbox(string environment, string rootDirectory)
    {
        if (!string.Equals(environment, "dev", StringComparison.Ordinal)
            && !string.Equals(environment, "live", StringComparison.Ordinal))
            throw new ArgumentException("The snapshot environment must be dev or live.", nameof(environment));
        this.environment = environment;
        this.rootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
            ? throw new ArgumentException("An outbox directory is required.", nameof(rootDirectory))
            : rootDirectory;
    }

    public IReadOnlyList<PendingRemoteSnapshotSave> LoadAll(string playerId)
    {
        string directory = PlayerDirectory(playerId);
        if (!Directory.Exists(directory)) return Array.Empty<PendingRemoteSnapshotSave>();

        string[] paths = Directory.GetFiles(directory, "*.json");
        Array.Sort(paths, StringComparer.Ordinal);
        List<PendingRemoteSnapshotSave> pending = new(paths.Length);
        HashSet<string> requestIds = new(StringComparer.Ordinal);
        long previousSequence = 0;
        foreach (string path in paths)
        {
            long sequence = ParseSequence(path);
            if (sequence <= previousSequence)
                throw new InvalidDataException("Pending snapshot requests are out of order.");
            previousSequence = sequence;
            if (new FileInfo(path).Length > MaximumEnvelopeBytes)
                throw new InvalidDataException("A pending snapshot request exceeds the outbox size limit.");

            StoredRemoteSnapshotSave stored;
            try { stored = JsonUtility.FromJson<StoredRemoteSnapshotSave>(File.ReadAllText(path)); }
            catch (Exception exception)
            {
                throw new InvalidDataException("A pending snapshot request cannot be read.", exception);
            }

            if (stored?.schemaVersion != 1
                || !string.Equals(stored.environment, environment, StringComparison.Ordinal)
                || !string.Equals(stored.playerId, playerId, StringComparison.Ordinal)
                || !IsValid(stored.request)
                || !requestIds.Add(stored.request.requestId))
                throw new InvalidDataException("A pending snapshot request is invalid.");

            pending.Add(new PendingRemoteSnapshotSave(path, stored.request));
        }

        return pending;
    }

    public PendingRemoteSnapshotSave Enqueue(string playerId, RemotePlayerSnapshotSaveRequest request)
    {
        PlayerAccountReset.ThrowIfBlocked();
        if (!IsValid(request))
            throw new ArgumentException("A complete snapshot request is required.", nameof(request));

        IReadOnlyList<PendingRemoteSnapshotSave> existing = LoadAll(playerId);
        foreach (PendingRemoteSnapshotSave pending in existing)
            if (string.Equals(pending.RequestId, request.requestId, StringComparison.Ordinal))
                throw new InvalidOperationException("The snapshot request is already pending.");

        string directory = PlayerDirectory(playerId);
        Directory.CreateDirectory(directory);
        long sequence = existing.Count == 0 ? 1 : ParseSequence(existing[existing.Count - 1].Path) + 1;
        string target = System.IO.Path.Combine(directory, sequence.ToString("D20") + ".json");
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string json = JsonUtility.ToJson(new StoredRemoteSnapshotSave
        {
            schemaVersion = 1,
            environment = environment,
            playerId = playerId,
            request = request
        });
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        if (bytes.LongLength > MaximumEnvelopeBytes)
            throw new InvalidDataException("A snapshot request exceeds the outbox size limit.");

        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            File.Move(temporary, target);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        // Return a new object from disk. The runtime snapshot can continue
        // changing while the transport waits for credentials; the transmitted
        // body must still match the durable replay body exactly.
        foreach (PendingRemoteSnapshotSave pending in LoadAll(playerId))
            if (string.Equals(pending.RequestId, request.requestId, StringComparison.Ordinal))
                return pending;
        throw new InvalidDataException("The written snapshot request could not be reloaded.");
    }

    public void ClearForAccountReset(string playerId)
    {
        string directory = PlayerDirectory(playerId);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    public void Remove(string playerId, string requestId)
    {
        foreach (PendingRemoteSnapshotSave pending in LoadAll(playerId))
        {
            if (!string.Equals(pending.RequestId, requestId, StringComparison.Ordinal)) continue;
            File.Delete(pending.Path);
            return;
        }

        throw new InvalidOperationException("The acknowledged snapshot request is missing from the outbox.");
    }

    static bool IsValid(RemotePlayerSnapshotSaveRequest request)
    {
        return request != null
            && !string.IsNullOrWhiteSpace(request.requestId)
            && Enum.TryParse(request.trigger, out RemotePlayerSnapshotSaveTrigger trigger)
            && string.Equals(trigger.ToString(), request.trigger, StringComparison.Ordinal)
            && request.expectedSnapshotVersion >= 0
            && request.snapshot != null
            && request.snapshot.snapshotVersion == request.expectedSnapshotVersion
            && ValidMailIds(request.mailIds);
    }

    static bool ValidMailIds(string[] ids)
    {
        if (ids == null || ids.Length == 0) return true;
        if (ids.Length > 100) return false;
        HashSet<string> unique = new(StringComparer.Ordinal);
        foreach (string id in ids)
            if (string.IsNullOrWhiteSpace(id) || !unique.Add(id)) return false;
        return true;
    }

    static long ParseSequence(string path)
    {
        if (!long.TryParse(System.IO.Path.GetFileNameWithoutExtension(path), out long sequence)
            || sequence <= 0)
            throw new InvalidDataException("A pending snapshot request filename is invalid.");
        return sequence;
    }

    string PlayerDirectory(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            throw new ArgumentException("A server player ID is required.", nameof(playerId));

        using SHA256 hash = SHA256.Create();
        byte[] digest = hash.ComputeHash(Encoding.UTF8.GetBytes(playerId));
        return System.IO.Path.Combine(rootDirectory, environment,
            BitConverter.ToString(digest).Replace("-", string.Empty));
    }
}
