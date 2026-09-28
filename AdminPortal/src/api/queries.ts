import type { RuntimeConfig } from "../app/runtimeConfig";
import {
  AuditPageSchema,
  DashboardSchema,
  PlayerDetailSchema,
  RunePageSchema,
  ServiceControlResponseSchema,
  UserListSchema,
  type ServiceControl,
} from "../types/api";
import { apiRequest } from "./client";

function queryString(values: Record<string, string | number | null | undefined>): string {
  const query = new URLSearchParams();
  Object.entries(values).forEach(([key, value]) => {
    if (value !== null && value !== undefined && value !== "") query.set(key, String(value));
  });
  const rendered = query.toString();
  return rendered ? `?${rendered}` : "";
}

export const adminApi = {
  dashboard: (config: RuntimeConfig) =>
    apiRequest(config, "/v1/dashboard", DashboardSchema),
  serviceControl: (config: RuntimeConfig) =>
    apiRequest(config, "/v1/service-control", ServiceControlResponseSchema),
  updateServiceControl: (
    config: RuntimeConfig,
    body: Omit<ServiceControl, "version" | "updatedAt" | "updatedBy" | "reason"> & {
      requestId: string;
      expectedVersion: number;
      reason: string;
    },
  ) => apiRequest(config, "/v1/service-control", ServiceControlResponseSchema, {
    method: "PUT",
    body: JSON.stringify(body),
  }),
  users: (config: RuntimeConfig, cursor?: string | null) =>
    apiRequest(config, `/v1/users${queryString({ limit: 25, cursor })}`, UserListSchema),
  player: (config: RuntimeConfig, playerId: string) =>
    apiRequest(config, `/v1/users/${encodeURIComponent(playerId)}`, PlayerDetailSchema),
  runes: (config: RuntimeConfig, playerId: string, cursor?: string | null) =>
    apiRequest(
      config,
      `/v1/users/${encodeURIComponent(playerId)}/runes${queryString({ limit: 50, cursor })}`,
      RunePageSchema,
    ),
  audit: (config: RuntimeConfig, cursor?: string | null, actorSub?: string) =>
    apiRequest(config, `/v1/audit${queryString({ limit: 25, cursor, actorSub })}`, AuditPageSchema),
};
