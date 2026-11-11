using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

public sealed class ProjectSHttpRequestException : Exception
{
    public long StatusCode { get; }
    public string ResponseBody { get; }

    public ProjectSHttpRequestException(long statusCode, string message, string responseBody)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }
}

internal sealed class ProjectSHttpResponse
{
    public long StatusCode { get; }
    public string Body { get; }

    public ProjectSHttpResponse(long statusCode, string body)
    {
        StatusCode = statusCode;
        Body = body;
    }
}

internal static class ProjectSHttpTransport
{
    internal static Task<ProjectSHttpResponse> SendJsonAsync(
        string method,
        string url,
        string jsonBody,
        IReadOnlyDictionary<string, string> headers,
        int timeoutSeconds,
        int retryCount,
        CancellationToken cancellationToken,
        bool showLoading = true)
    {
        byte[] bodyBytes = string.IsNullOrEmpty(jsonBody)
            ? Array.Empty<byte>()
            : Encoding.UTF8.GetBytes(jsonBody);
        return SendWithRetryAsync(
            method,
            url,
            bodyBytes,
            headers,
            timeoutSeconds,
            retryCount,
            cancellationToken,
            showLoading);
    }

    static async Task<ProjectSHttpResponse> SendWithRetryAsync(
        string method,
        string url,
        byte[] bodyBytes,
        IReadOnlyDictionary<string, string> headers,
        int timeoutSeconds,
        int retryCount,
        CancellationToken cancellationToken,
        bool showLoading)
    {
        using (showLoading ? PlayLoading.BeginBackendRequest() : null)
        {
            int maximumAttempts = 1 + Mathf.Clamp(retryCount, 0, 4);
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return await SendOnceAsync(
                        method,
                        url,
                        bodyBytes,
                        headers,
                        timeoutSeconds,
                        cancellationToken);
                }
                catch (ProjectSHttpRequestException exception)
                    when (attempt < maximumAttempts
                        && ProjectSNetworkRetryPolicy.IsTransientStatusCode(exception.StatusCode))
                {
                    await Task.Delay(
                        ProjectSNetworkRetryPolicy.DelayAfterFailure(attempt),
                        cancellationToken);
                }
            }
        }
    }

    static async Task<ProjectSHttpResponse> SendOnceAsync(
        string method,
        string url,
        byte[] bodyBytes,
        IReadOnlyDictionary<string, string> headers,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using (UnityWebRequest request = new(url, method))
        {
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = Mathf.Clamp(timeoutSeconds, 3, 30);
            string requestContentType = "application/json";
            if (headers != null && headers.TryGetValue("Content-Type", out string requestedContentType))
            {
                requestContentType = requestedContentType;
            }

            if (bodyBytes != null && bodyBytes.Length > 0)
            {
                request.uploadHandler = new UploadHandlerRaw(bodyBytes)
                {
                    contentType = requestContentType
                };
            }

            if (headers != null)
            {
                foreach (KeyValuePair<string, string> header in headers)
                {
                    request.SetRequestHeader(header.Key, header.Value);
                }
            }

            using (cancellationToken.Register(request.Abort))
            {
                UnityWebRequestAsyncOperation operation = request.SendWebRequest();
                while (!operation.isDone)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            string responseBody = request.downloadHandler?.text ?? string.Empty;
            if (request.result != UnityWebRequest.Result.Success)
            {
                string message = string.IsNullOrWhiteSpace(request.error)
                    ? $"HTTP {request.responseCode}"
                    : request.error;
                throw new ProjectSHttpRequestException(request.responseCode, message, responseBody);
            }

            return new ProjectSHttpResponse(request.responseCode, responseBody);
        }
    }
}

public static class ProjectSNetworkRetryPolicy
{
    static readonly System.Random RetryRandom = new();
    static readonly object RetryRandomLock = new();
    public static bool IsTransientStatusCode(long statusCode)
    {
        return statusCode <= 0
            || statusCode == 408
            || statusCode == 425
            || statusCode == 429
            || (statusCode >= 500 && statusCode <= 599);
    }

    public static TimeSpan DelayAfterFailure(int failedAttempt)
    {
        int boundedAttempt = Mathf.Clamp(failedAttempt, 1, 4);
        // Spread clients across the retry window instead of synchronizing failures.
        double fraction;
        lock (RetryRandomLock) fraction = RetryRandom.NextDouble();
        return TimeSpan.FromMilliseconds(fraction * 250 * (1 << (boundedAttempt - 1)));
    }
}
