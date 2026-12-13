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

// The API client depends on temporary AWS credentials, independently of how
// the player's identity is established. An account provider can replace the
// guest implementation without changing reward or snapshot requests.
public interface IAwsCredentialProvider
{
    Task<AwsTemporaryCredentials> GetCredentialsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Uses Cognito Identity Pool's unauthenticated flow. The identity ID is retained
/// in PlayerPrefs so the same installed guest keeps the same server player state.
/// It is not a secret and does not grant API access without a fresh session token.
/// </summary>
public sealed class CognitoGuestCredentialProvider : IAwsCredentialProvider, IDisposable
{
    const string CognitoTargetPrefix = "com.amazonaws.cognito.identity.model.AWSCognitoIdentityService.";
    const string IdentityStorageKeyPrefix = "ProjectS.GuestIdentity.";

    readonly string region;
    readonly string identityPoolId;
    readonly int timeoutSeconds;
    readonly int retryCount;
    readonly bool persistIdentity;
#if PROJECTS_INTERNAL_BILLING_TEST
    readonly string fixedInternalBillingIdentity;
#endif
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
        retryCount = settings.RequestRetryCount;
        this.persistIdentity = persistIdentity;
#if PROJECTS_INTERNAL_BILLING_TEST
        fixedInternalBillingIdentity = ProjectSInternalBillingTestConfig.LoadRequired(settings);
#endif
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
            catch (ProjectSHttpRequestException exception)
                when (CognitoIdentityErrorClassifier.IsIdentityGone(exception.ResponseBody))
            {
#if PROJECTS_INTERNAL_BILLING_TEST
                // Never replace the selected paid-test account automatically.
                throw new InvalidOperationException("The internal billing test identity is unavailable.");
#else
                // A stale or deleted identity is recoverable for a guest. Clear just
                // this local identity and obtain a new guest identity once.
                ClearCachedIdentity();
                identityId = await GetOrCreateIdentityIdAsync(cancellationToken);
                cachedCredentials = await RequestCredentialsAsync(identityId, cancellationToken);
#endif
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
#if PROJECTS_INTERNAL_BILLING_TEST
        if (persistIdentity)
        {
            string previous = CognitoGuestIdentityStorage.Load(IdentityStorageKey);
            if (!string.IsNullOrEmpty(previous) && previous != fixedInternalBillingIdentity)
                throw new InvalidOperationException("A different internal test identity is already stored.");
            if (string.IsNullOrEmpty(previous)) CognitoGuestIdentityStorage.Save(IdentityStorageKey, fixedInternalBillingIdentity);
        }
        cachedIdentityId = fixedInternalBillingIdentity;
        return cachedIdentityId;
#else
        if (!string.IsNullOrWhiteSpace(cachedIdentityId))
        {
            return cachedIdentityId;
        }

        if (persistIdentity)
        {
            cachedIdentityId = CognitoGuestIdentityStorage.Load(IdentityStorageKey);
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
            CognitoGuestIdentityStorage.Save(IdentityStorageKey, cachedIdentityId);
        }
        return cachedIdentityId;
#endif
    }

    async Task<AwsTemporaryCredentials> RequestCredentialsAsync(
        string identityId,
        CancellationToken cancellationToken)
    {
        CognitoGetCredentialsResponse response = await SendCognitoRequestAsync<CognitoGetCredentialsResponse>(
            "GetCredentialsForIdentity",
            new CognitoGetCredentialsRequest { IdentityId = identityId },
            cancellationToken);
#if PROJECTS_INTERNAL_BILLING_TEST
        ProjectSInternalBillingTestConfig.ValidateReturnedIdentity(fixedInternalBillingIdentity, response?.IdentityId);
#endif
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
            retryCount,
            cancellationToken);
        TResponse result = JsonUtility.FromJson<TResponse>(response.Body);
        if (result == null)
        {
            throw new InvalidOperationException($"Cognito {operation} returned an invalid response.");
        }

        return result;
    }

    string IdentityStorageKey => CreateIdentityStorageKey(identityPoolId);

    public static string CreateIdentityStorageKey(string poolId)
    {
        if (string.IsNullOrWhiteSpace(poolId))
            throw new ArgumentException("An identity pool ID is required.", nameof(poolId));
        return IdentityStorageKeyPrefix + poolId.Trim().Replace(':', '_');
    }

    void ClearCachedIdentity()
    {
        cachedIdentityId = null;
        cachedCredentials = null;
        if (persistIdentity)
        {
            CognitoGuestIdentityStorage.Delete(IdentityStorageKey);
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
        public string IdentityId;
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

public static class CognitoGuestIdentityStorage
{
    public static string Load(string key)
    {
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active) return EditorFirstLaunchTest.GetString(key).Trim();
#endif
        return PlayerPrefs.GetString(key, string.Empty)?.Trim();
    }

    public static void Save(string key, string identityId)
    {
        if (string.IsNullOrWhiteSpace(identityId))
            throw new ArgumentException("A Cognito identity ID is required.", nameof(identityId));
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active) { EditorFirstLaunchTest.SetString(key, identityId.Trim()); return; }
#endif
        PlayerPrefs.SetString(key, identityId.Trim());
        PlayerPrefs.Save();
    }

    public static void Delete(string key)
    {
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active) { EditorFirstLaunchTest.DeleteKey(key); return; }
#endif
        PlayerPrefs.DeleteKey(key);
        PlayerPrefs.Save();
    }
}

public static class CognitoIdentityErrorClassifier
{
    public static bool IsIdentityGone(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return false;

        CognitoErrorResponse error;
        try
        {
            error = JsonUtility.FromJson<CognitoErrorResponse>(responseBody);
        }
        catch (ArgumentException)
        {
            return false;
        }

        string errorType = error?.__type;
        if (string.IsNullOrWhiteSpace(errorType))
            return false;

        int separatorIndex = errorType.LastIndexOf('#');
        if (separatorIndex >= 0 && separatorIndex + 1 < errorType.Length)
            errorType = errorType.Substring(separatorIndex + 1);

        return string.Equals(
            errorType,
            "ResourceNotFoundException",
            StringComparison.Ordinal);
    }

    [Serializable]
    sealed class CognitoErrorResponse
    {
        public string __type;
    }
}
