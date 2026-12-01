import { z, type ZodType } from "zod";
import type { RuntimeConfig } from "../app/runtimeConfig";
import { clearSession, validAccessToken } from "../auth/authClient";

const ErrorBodySchema = z.object({
  error: z.string(),
  message: z.string().optional(),
  correlationId: z.string().optional(),
});

const bossErrorMessages: Record<string, string> = {
  BOSS_SEASON_NOT_CONFIGURED: "시즌 초기 설정이 필요합니다. 시즌 시드 등록 후 다시 조회해 주세요.",
  BOSS_SEASON_VERSION_CONFLICT: "다른 변경이 먼저 저장되었습니다. 최신 설정을 조회한 뒤 다시 시도해 주세요.",
  BOSS_SEASON_CLOSED: "이미 종료된 시즌은 일정이나 점수를 수정할 수 없습니다.",
  BOSS_SEASON_END_INVALID: "종료 시각을 확인해 주세요. 새 종료 시각은 현재보다 최소 5분 뒤여야 합니다.",
  BOSS_SEASON_CONFIGURATION_LOCKED: "시작된 시즌의 보스와 보상표는 변경할 수 없습니다. 다음 시즌을 선택해 주세요.",
  BOSS_SEASON_CONFIGURATION_INVALID: "등록된 보스 콘텐츠 또는 보상표를 확인해 주세요.",
  BOSS_SETTLEMENT_ALREADY_COMPLETE: "이미 보상 발행이 완료된 시즌입니다.",
  BOSS_SETTLEMENT_BUSY: "정산이 진행 중입니다. 잠시 후 진행 상태를 확인해 주세요.",
  BOSS_SETTLEMENT_NOT_STARTED: "아직 정산이 시작되지 않은 시즌입니다.",
  BOSS_SEASON_MAIL_CANNOT_CANCEL: "시즌 랭킹 보상 우편은 취소할 수 없습니다.",
  BOSS_CURSOR_INVALID: "조회 범위가 변경되었습니다. 처음부터 다시 조회해 주세요.",
  BOSS_REQUEST_INVALID: "입력한 설정을 확인해 주세요.",
};

const playerDataErrorMessages: Record<string, string> = {
  PLAYER_DATA_VERSION_CONFLICT: "다른 변경이 먼저 저장되었습니다. 최신 원본을 불러온 뒤 다시 수정해 주세요.",
  PLAYER_DATA_ACTIVE_BATTLE: "진행 중인 전투를 종료하거나 취소한 뒤 수정해 주세요.",
  PLAYER_DATA_NO_CHANGES: "원본과 같은 값입니다. 변경할 값을 입력해 주세요.",
};

const tableErrorMessages: Record<string, string> = {
  TABLE_VERSION_CONFLICT: "다른 관리자가 먼저 값을 변경했습니다. 최신 표를 다시 불러온 뒤 시도해 주세요.",
  TABLE_NO_CHANGES: "현재 게시된 값과 같습니다. 변경할 값이 없습니다.",
  TABLE_VERSION_NOT_FOUND: "되돌릴 버전을 찾을 수 없습니다.",
  TABLE_INVALID: "CSV 내용을 확인해 주세요.",
  TABLE_NOT_FOUND: "존재하지 않는 표입니다.",
  TABLE_SOURCE_CHANGED: "미리보기 이후 DEV 값이 바뀌었습니다. 다시 비교한 뒤 적용해 주세요.",
};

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
      parsed.success ? (parsed.data.message ?? playerDataErrorMessages[parsed.data.error] ?? bossErrorMessages[parsed.data.error] ?? tableErrorMessages[parsed.data.error] ?? parsed.data.error) : `관리자 API 오류 (${response.status})`,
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
