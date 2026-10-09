import type { RuntimeConfig } from "../app/runtimeConfig";
import type { AdminEnvironment } from "../app/AdminEnvironmentContext";
import {
  AuditPageSchema,
  DataEnvironmentSchema,
  DashboardSchema,
  DailyLoginAdjustmentResponseSchema,
  PlayerDetailSchema,
  RunePageSchema,
  MailCatalogSchema,
  SentMailPageSchema,
  SendMailResponseSchema,
  CancelMailResponseSchema,
  ServiceControlResponseSchema,
  UserListSchema,
  type ServiceControl,
} from "../types/api";
import { AdminApiError, apiRequest } from "./client";

const DashboardTransportSchema = DashboardSchema.extend({ dataEnvironment: DataEnvironmentSchema.optional() });
const UserListTransportSchema = UserListSchema.extend({ dataEnvironment: DataEnvironmentSchema.optional() });
const PlayerDetailTransportSchema = PlayerDetailSchema.extend({ dataEnvironment: DataEnvironmentSchema.optional() });
const RunePageTransportSchema = RunePageSchema.extend({ dataEnvironment: DataEnvironmentSchema.optional() });
const DailyLoginAdjustmentTransportSchema = DailyLoginAdjustmentResponseSchema.extend({ dataEnvironment: DataEnvironmentSchema.optional() });

function queryString(values: Record<string, string | number | null | undefined>): string {
  const query = new URLSearchParams();
  Object.entries(values).forEach(([key, value]) => {
    if (value !== null && value !== undefined && value !== "") query.set(key, String(value));
  });
  const rendered = query.toString();
  return rendered ? `?${rendered}` : "";
}

export const adminApi = {
  dashboard: (config: RuntimeConfig, environment: AdminEnvironment) =>
    checkedEnvironment(apiRequest(config, environmentPath(config, environment, "/dashboard"), DashboardTransportSchema), environment, config),
  serviceControl: (config: RuntimeConfig, environment: AdminEnvironment) =>
    apiRequest(config, environmentPath(config, environment, "/service-control"), ServiceControlResponseSchema),
  updateServiceControl: (
    config: RuntimeConfig,
    environment: AdminEnvironment,
    body: Omit<ServiceControl, "version" | "updatedAt" | "updatedBy" | "reason"> & {
      requestId: string;
      expectedVersion: number;
      reason: string;
    },
  ) => apiRequest(config, environmentPath(config, environment, "/service-control"), ServiceControlResponseSchema, {
    method: "PUT",
    body: JSON.stringify(body),
  }),
  users: (config: RuntimeConfig, environment: AdminEnvironment, cursor?: string | null) =>
    checkedEnvironment(apiRequest(config, `${environmentPath(config, environment, "/users")}${queryString({ limit: 25, cursor })}`, UserListTransportSchema), environment, config),
  player: (config: RuntimeConfig, environment: AdminEnvironment, playerId: string) =>
    checkedEnvironment(apiRequest(config, environmentPath(config, environment, `/users/${encodeURIComponent(playerId)}`), PlayerDetailTransportSchema), environment, config),
  adjustDailyLogin: (
    config: RuntimeConfig,
    environment: AdminEnvironment,
    playerId: string,
    body: { requestId: string; expectedVersion: number; nextDay: number; lastClaimDayKey: string; reason: string },
  ) => checkedEnvironment(apiRequest(
    config,
    environmentPath(config, environment, `/users/${encodeURIComponent(playerId)}/daily-login`),
    DailyLoginAdjustmentTransportSchema,
    { method: "PUT", body: JSON.stringify(body) },
  ), environment, config),
  runes: (config: RuntimeConfig, environment: AdminEnvironment, playerId: string, cursor?: string | null) =>
    checkedEnvironment(apiRequest(
      config,
      `${environmentPath(config, environment, `/users/${encodeURIComponent(playerId)}/runes`)}${queryString({ limit: 50, cursor })}`,
      RunePageTransportSchema,
    ), environment, config),
  audit: (config: RuntimeConfig, environment: AdminEnvironment, cursor?: string | null, actorSub?: string) =>
    apiRequest(config, `${environmentPath(config, environment, "/audit")}${queryString({ limit: 25, cursor, actorSub })}`, AuditPageSchema),
  mailCatalog: (config: RuntimeConfig, environment: AdminEnvironment) =>
    apiRequest(config, environmentPath(config, environment, "/mails/catalog"), MailCatalogSchema),
  mails: (config: RuntimeConfig, environment: AdminEnvironment, cursor?: string | null) =>
    checkedEnvironment(apiRequest(config,
      `${environmentPath(config, environment, "/mails")}${queryString({ limit: 25, cursor })}`,
      SentMailPageSchema), environment, config),
  sendMail: (config: RuntimeConfig, environment: AdminEnvironment, body: {
    requestId: string; scope: "ALL" | "PLAYER"; playerId: string | null;
    itemId: string; quantity: number; title: { ko: string; en: string; ja: string };
    body: { ko: string; en: string; ja: string }; expiresAt: number; reason: string;
  }) => checkedEnvironment(apiRequest(config, environmentPath(config, environment, "/mails"),
    SendMailResponseSchema, { method: "POST", body: JSON.stringify(body) }), environment, config),
  cancelMail: (config: RuntimeConfig, environment: AdminEnvironment, mailId: string,
    body: { requestId: string; reason: string }) => checkedEnvironment(apiRequest(config,
      environmentPath(config, environment, `/mails/${encodeURIComponent(mailId)}/cancel`),
      CancelMailResponseSchema, { method: "POST", body: JSON.stringify(body) }), environment, config),
};

function environmentPath(config: RuntimeConfig, environment: AdminEnvironment, path: string): string {
  if (config.portalMode === "dev-only") {
    if (environment !== "dev") {
      throw new AdminApiError(404, "DATA_ENVIRONMENT_UNAVAILABLE", "라이브 서버가 연결되지 않았습니다.");
    }
    return `/v1${path}`;
  }
  return `/v1/environments/${environment}${path}`;
}

async function checkedEnvironment<T extends { dataEnvironment?: AdminEnvironment }>(
  request: Promise<T>,
  expected: AdminEnvironment,
  config: RuntimeConfig,
): Promise<T & { dataEnvironment: AdminEnvironment }> {
  const result = await request;
  if (result.dataEnvironment === undefined) {
    if (config.portalMode === "dev-only" && expected === "dev") {
      return { ...result, dataEnvironment: "dev" };
    }
    throw new AdminApiError(502, "DATA_ENVIRONMENT_MISSING", "응답에서 데이터 서버를 확인할 수 없습니다.");
  }
  if (result.dataEnvironment !== expected) {
    throw new AdminApiError(502, "DATA_ENVIRONMENT_MISMATCH", "조회한 데이터 서버가 선택한 서버와 다릅니다.");
  }
  return { ...result, dataEnvironment: result.dataEnvironment };
}
