using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Minimal SigV4 signer for the ProjectS API Gateway guest endpoints. It does
/// not manage credentials; it signs a request using the short-lived credentials
/// received from Cognito Identity Pools.
/// </summary>
public static class AwsSigV4Signer
{
    const string Algorithm = "AWS4-HMAC-SHA256";
    const string Terminal = "aws4_request";

    public static AwsSignedRequestHeaders Sign(
        string method,
        Uri requestUri,
        string region,
        string service,
        AwsTemporaryCredentials credentials,
        byte[] payload,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(method))
        {
            throw new ArgumentException("An HTTP method is required.", nameof(method));
        }

        if (requestUri == null || !requestUri.IsAbsoluteUri)
        {
            throw new ArgumentException("An absolute request URI is required.", nameof(requestUri));
        }

        if (!string.IsNullOrWhiteSpace(requestUri.Query))
        {
            throw new NotSupportedException("The current ProjectS guest API does not use query parameters.");
        }

        if (string.IsNullOrWhiteSpace(region) || string.IsNullOrWhiteSpace(service))
        {
            throw new ArgumentException("A region and AWS service name are required.");
        }

        if (credentials == null || !credentials.IsComplete)
        {
            throw new ArgumentException("Complete temporary AWS credentials are required.", nameof(credentials));
        }

        payload ??= Array.Empty<byte>();
        string amzDate = utcNow.ToUniversalTime().ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        string dateStamp = utcNow.ToUniversalTime().ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string payloadHash = ComputeSha256Hex(payload);
        string host = requestUri.IsDefaultPort
            ? requestUri.Host
            : $"{requestUri.Host}:{requestUri.Port}";
        const string contentType = "application/json";
        const string signedHeaders = "content-type;host;x-amz-content-sha256;x-amz-date;x-amz-security-token";
        string canonicalHeaders =
            $"content-type:{contentType}\n" +
            $"host:{host}\n" +
            $"x-amz-content-sha256:{payloadHash}\n" +
            $"x-amz-date:{amzDate}\n" +
            $"x-amz-security-token:{credentials.SessionToken}\n";
        string canonicalRequest =
            $"{method.ToUpperInvariant()}\n" +
            $"{CanonicalizePath(requestUri.AbsolutePath)}\n" +
            "\n" +
            canonicalHeaders +
            "\n" +
            signedHeaders +
            "\n" +
            payloadHash;
        string credentialScope = $"{dateStamp}/{region}/{service}/{Terminal}";
        string stringToSign =
            $"{Algorithm}\n" +
            $"{amzDate}\n" +
            $"{credentialScope}\n" +
            ComputeSha256Hex(Encoding.UTF8.GetBytes(canonicalRequest));

        byte[] signingKey = DeriveSigningKey(credentials.SecretKey, dateStamp, region, service);
        string signature = ToHex(Hmac(signingKey, stringToSign));
        string authorization =
            $"{Algorithm} Credential={credentials.AccessKeyId}/{credentialScope}, " +
            $"SignedHeaders={signedHeaders}, Signature={signature}";

        return new AwsSignedRequestHeaders(amzDate, payloadHash, credentials.SessionToken, authorization);
    }

    public static string ComputeSha256Hex(byte[] value)
    {
        using SHA256 sha256 = SHA256.Create();
        return ToHex(sha256.ComputeHash(value ?? Array.Empty<byte>()));
    }

    static byte[] DeriveSigningKey(string secretKey, string dateStamp, string region, string service)
    {
        byte[] dateKey = Hmac(Encoding.UTF8.GetBytes("AWS4" + secretKey), dateStamp);
        byte[] regionKey = Hmac(dateKey, region);
        byte[] serviceKey = Hmac(regionKey, service);
        return Hmac(serviceKey, Terminal);
    }

    static byte[] Hmac(byte[] key, string value)
    {
        using HMACSHA256 hmac = new(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(value));
    }

    static string CanonicalizePath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "/";
        }

        string[] segments = path.Split('/');
        for (int index = 0; index < segments.Length; index++)
        {
            segments[index] = PercentEncode(Uri.UnescapeDataString(segments[index]));
        }

        return string.Join("/", segments);
    }

    static string PercentEncode(string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        StringBuilder builder = new(bytes.Length);
        foreach (byte valueByte in bytes)
        {
            bool isUnreserved = (valueByte >= 'A' && valueByte <= 'Z')
                || (valueByte >= 'a' && valueByte <= 'z')
                || (valueByte >= '0' && valueByte <= '9')
                || valueByte == '-' || valueByte == '_' || valueByte == '.' || valueByte == '~';
            if (isUnreserved)
            {
                builder.Append((char)valueByte);
            }
            else
            {
                builder.Append('%');
                builder.Append(valueByte.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    static string ToHex(byte[] bytes)
    {
        StringBuilder builder = new(bytes.Length * 2);
        foreach (byte value in bytes)
        {
            builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }
}

public sealed class AwsSignedRequestHeaders
{
    public string AmzDate { get; }
    public string PayloadHash { get; }
    public string SessionToken { get; }
    public string Authorization { get; }

    public AwsSignedRequestHeaders(
        string amzDate,
        string payloadHash,
        string sessionToken,
        string authorization)
    {
        AmzDate = amzDate;
        PayloadHash = payloadHash;
        SessionToken = sessionToken;
        Authorization = authorization;
    }
}
