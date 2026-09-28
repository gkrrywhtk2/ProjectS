using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public sealed class AwsTemporaryCredentials
{
    public string AccessKeyId { get; }
    public string SecretKey { get; }
    public string SessionToken { get; }
    public DateTimeOffset ExpiresAt { get; }

    public bool IsComplete => !string.IsNullOrWhiteSpace(AccessKeyId)
        && !string.IsNullOrWhiteSpace(SecretKey)
        && !string.IsNullOrWhiteSpace(SessionToken);

    public AwsTemporaryCredentials(
        string accessKeyId,
        string secretKey,
        string sessionToken,
        DateTimeOffset expiresAt)
    {
        AccessKeyId = accessKeyId;
        SecretKey = secretKey;
        SessionToken = sessionToken;
        ExpiresAt = expiresAt;
    }

    public bool IsUsable(DateTimeOffset now)
    {
        return IsComplete && ExpiresAt > now.AddMinutes(2);
    }
}

public interface IAwsGuestCredentialProvider
{
    Task<AwsTemporaryCredentials> GetCredentialsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Uses Cognito Identity Pool's unauthenticated flow. The identity ID is retained
/// in PlayerPrefs so the same installed guest keeps the same server player state.
/// It is not a secret and does not grant API access without a fresh session token.
/// </summary>
public sealed class CognitoGuestCredentialProvider : IAwsGuestCredentialProvider, IDisposable
{
    const string CognitoTargetPrefix = "com.amazonaws.cognito.identity.model.AWSCognitoIdentityService.";
    const string IdentityStorageKeyPrefix = "ProjectS.GuestIdentity.";

    readonly string region;
    readonly string identityPoolId;
    readonly int timeoutSeconds;
    readonly bool persistIdentity;
    readonly SemaphoreSlim credentialGate = new(1, 1);

    AwsTemporaryCredentials cachedCredentials;
    string cachedIdentityId;
    bool disposed;

    public CognitoGuestCredentialProvider(
        ProjectSBackendSettings settings,
        bool persistIdentity = true)
    {
        if (settings == null || !settings.IsConfigured)
        {
            throw new ArgumentException("Configured ProjectS backend settings are required.", nameof(settings));
        }

        region = settings.Region;
        identityPoolId = settings.IdentityPoolId;
        timeoutSeconds = settings.RequestTimeoutSeconds;
        this.persistIdentity = persistIdentity;
    }

    public async Task<AwsTemporaryCredentials> GetCredentialsAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (cachedCredentials != null && cachedCredentials.IsUsable(DateTimeOffset.UtcNow))
        {
            return cachedCredentials;
        }

        await credentialGate.WaitAsync(cancellationToken);
        try
        {
            if (cachedCredentials != null && cachedCredentials.IsUsable(DateTimeOffset.UtcNow))
            {
                return cachedCredentials;
            }

            string identityId = await GetOrCreateIdentityIdAsync(cancellationToken);
            try
            {
                cachedCredentials = await RequestCredentialsAsync(identityId, cancellationToken);
            }
            catch (ProjectSHttpRequestException exception) when (exception.StatusCode == 400)
            {
                // A stale or deleted identity is recoverable for a guest. Clear just
                // this local identity and obtain a new guest identity once.
                ClearCachedIdentity();
                identityId = await GetOrCreateIdentityIdAsync(cancellationToken);
                cachedCredentials = await RequestCredentialsAsync(identityId, cancellationToken);
            }

            return cachedCredentials;
        }
        finally
        {
            credentialGate.Release();
        }
    }

    async Task<string> GetOrCreateIdentityIdAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(cachedIdentityId))
        {
            return cachedIdentityId;
        }

        if (persistIdentity)
        {
            cachedIdentityId = PlayerPrefs.GetString(IdentityStorageKey, string.Empty)?.Trim();
            if (!string.IsNullOrWhiteSpace(cachedIdentityId))
            {
                return cachedIdentityId;
            }
        }

        CognitoGetIdResponse response = await SendCognitoRequestAsync<CognitoGetIdResponse>(
            "GetId",
            new CognitoGetIdRequest { IdentityPoolId = identityPoolId },
            cancellationToken);
        if (response == null || string.IsNullOrWhiteSpace(response.IdentityId))
        {
            throw new InvalidOperationException("Cognito did not return a guest identity ID.");
        }

        cachedIdentityId = response.IdentityId.Trim();
        if (persistIdentity)
        {
            PlayerPrefs.SetString(IdentityStorageKey, cachedIdentityId);
            PlayerPrefs.Save();
        }
        return cachedIdentityId;
    }

    async Task<AwsTemporaryCredentials> RequestCredentialsAsync(
        string identityId,
        CancellationToken cancellationToken)
    {
        CognitoGetCredentialsResponse response = await SendCognitoRequestAsync<CognitoGetCredentialsResponse>(
            "GetCredentialsForIdentity",
            new CognitoGetCredentialsRequest { IdentityId = identityId },
            cancellationToken);
        if (response?.Credentials == null
            || string.IsNullOrWhiteSpace(response.Credentials.AccessKeyId)
            || string.IsNullOrWhiteSpace(response.Credentials.SecretKey)
            || string.IsNullOrWhiteSpace(response.Credentials.SessionToken)
            || response.Credentials.Expiration <= 0d)
        {
            throw new InvalidOperationException("Cognito returned incomplete temporary credentials.");
        }

        DateTimeOffset expiresAt = DateTimeOffset.FromUnixTimeSeconds(
            (long)Math.Floor(response.Credentials.Expiration));
        return new AwsTemporaryCredentials(
            response.Credentials.AccessKeyId,
            response.Credentials.SecretKey,
            response.Credentials.SessionToken,
            expiresAt);
    }

    async Task<TResponse> SendCognitoRequestAsync<TResponse>(
        string operation,
        object requestBody,
        CancellationToken cancellationToken)
        where TResponse : class
    {
        string endpoint = $"https://cognito-identity.{region}.amazonaws.com/";
        string body = JsonUtility.ToJson(requestBody);
        IReadOnlyDictionary<string, string> headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/x-amz-json-1.1",
            ["X-Amz-Target"] = CognitoTargetPrefix + operation
        };
        ProjectSHttpResponse response = await ProjectSHttpTransport.SendJsonAsync(
            "POST",
            endpoint,
            body,
            headers,
            timeoutSeconds,
            cancellationToken);
        TResponse result = JsonUtility.FromJson<TResponse>(response.Body);
        if (result == null)
        {
            throw new InvalidOperationException($"Cognito {operation} returned an invalid response.");
        }

        return result;
    }

    string IdentityStorageKey => IdentityStorageKeyPrefix + identityPoolId.Replace(':', '_');

    void ClearCachedIdentity()
    {
        cachedIdentityId = null;
        cachedCredentials = null;
        if (persistIdentity)
        {
            PlayerPrefs.DeleteKey(IdentityStorageKey);
            PlayerPrefs.Save();
        }
    }

    void ThrowIfDisposed()
    {
        if (disposed)
        {
            throw new ObjectDisposedException(nameof(CognitoGuestCredentialProvider));
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        credentialGate.Dispose();
    }

    [Serializable]
    sealed class CognitoGetIdRequest
    {
        public string IdentityPoolId;
    }

    [Serializable]
    sealed class CognitoGetIdResponse
    {
        public string IdentityId;
    }

    [Serializable]
    sealed class CognitoGetCredentialsRequest
    {
        public string IdentityId;
    }

    [Serializable]
    sealed class CognitoGetCredentialsResponse
    {
        public CognitoCredentials Credentials;
    }

    [Serializable]
    sealed class CognitoCredentials
    {
        public string AccessKeyId;
        public string SecretKey;
        public string SessionToken;
        public double Expiration;
    }
}
