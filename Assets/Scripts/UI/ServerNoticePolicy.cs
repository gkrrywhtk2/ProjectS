using System;

/// <summary>Only maps transport failures that need an actionable player notice.</summary>
public static class ServerNoticePolicy
{
    public static string BodyKey(Exception error, bool write)
    {
        while (error != null)
        {
            long status = error is RemotePlayerApiException api ? api.StatusCode
                : error is ProjectSHttpRequestException http ? http.StatusCode : long.MinValue;
            if (status != long.MinValue)
            {
                if (status == 401 || status == 403) return "system.notice.auth";
                if (status == 409)
                    return error is RemotePlayerApiException conflict
                        && (conflict.ErrorCode == "STATE_REVISION_CONFLICT"
                            || conflict.ErrorCode == "PROGRESSION_REVISION_CONFLICT")
                        ? "system.notice.conflict" : null;
                if (status <= 0 || status == 408 || status == 425 || status == 429 || status >= 500)
                {
                    if (write) return "system.notice.pending";
                    if (status == 429) return "system.notice.busy";
                    if (status >= 500) return "system.notice.server";
                    return "system.notice.offline";
                }
                return null;
            }
            error = error.InnerException;
        }
        return null;
    }
}
