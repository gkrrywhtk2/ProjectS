import { z, type ZodType } from "zod";
import type { RuntimeConfig } from "../app/runtimeConfig";
import { clearSession, validAccessToken } from "../auth/authClient";

const ErrorBodySchema = z.object({
  error: z.string(),
  message: z.string().optional(),
  correlationId: z.string().optional(),
});

export class AdminApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly code: string,
    message: string,
    public readonly correlationId?: string,
  ) {
    super(message);
  }
}

export async function apiRequest<T>(
  config: RuntimeConfig,
  path: string,
  schema: ZodType<T>,
  init: RequestInit = {},
): Promise<T> {
  let accessToken: string;
  try {
    accessToken = await validAccessToken(config);
  } catch (error) {
    clearSession();
    window.location.replace("/login");
    throw new AdminApiError(401, "ADMIN_AUTH_REQUIRED", "관리자 로그인이 필요합니다.");
  }
  const response = await fetch(`${config.apiBaseUrl.replace(/\/$/, "")}${path}`, {
    ...init,
    headers: {
      Authorization: `Bearer ${accessToken}`,
      "Content-Type": "application/json",
      ...init.headers,
    },
  });
  if (!response.ok) {
    const parsed = ErrorBodySchema.safeParse(await safeJson(response));
    if (response.status === 401) {
      clearSession();
      window.location.replace("/login");
    }
    throw new AdminApiError(
      response.status,
      parsed.success ? parsed.data.error : "ADMIN_API_ERROR",
      parsed.success ? (parsed.data.message ?? parsed.data.error) : `관리자 API 오류 (${response.status})`,
      parsed.success ? parsed.data.correlationId : undefined,
    );
  }
  const body = await safeJson(response);
  const parsed = schema.safeParse(body);
  if (!parsed.success) {
    throw new AdminApiError(
      500,
      "INVALID_API_RESPONSE",
      "관리자 API 응답 형식이 올바르지 않습니다.",
      response.headers.get("X-Correlation-Id") ?? undefined,
    );
  }
  return parsed.data;
}

async function safeJson(response: Response): Promise<unknown> {
  try {
    return await response.json();
  } catch {
    return null;
  }
}
