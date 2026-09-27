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
        CancellationToken cancellationToken)
    {
        byte[] bodyBytes = string.IsNullOrEmpty(jsonBody)
            ? Array.Empty<byte>()
            : Encoding.UTF8.GetBytes(jsonBody);
        return SendAsync(
            method,
            url,
            bodyBytes,
            headers,
            timeoutSeconds,
            cancellationToken);
    }

    static async Task<ProjectSHttpResponse> SendAsync(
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
