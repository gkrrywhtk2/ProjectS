import { afterEach, beforeEach, expect, it, vi } from "vitest";
import type { RuntimeConfig } from "../app/runtimeConfig";
import { EditablePlayerDataSchema } from "../types/api";
import { adminApi } from "./queries";

const playerId = "c392e8b7-c03e-4374-a0db-c383230e0e5a";
const config: RuntimeConfig = {
  apiBaseUrl: "https://api.example.com", cognitoDomain: "https://login.example.com",
  clientId: "admin-client", userPoolId: "ap-northeast-2_example", region: "ap-northeast-2",
  redirectUri: "https://admin.example.com/auth/callback", logoutUri: "https://admin.example.com/login",
};
const body = { requestId: "c85b9f24-9738-4cc7-8c9e-ad749d08ddba", expectedVersion: 4,
  reason: "Restore quest reward", value: { gold: 30, gem: 2 } };
const result = { playerId, section: "wallet", version: 5, auditEventId: "audit-1", changedAt: 1, replayed: false };
const response = (data: unknown, status = 200) => ({ ok: status < 400, status, json: async () => data,
  headers: { get: () => null } }) as unknown as Response;

beforeEach(() => {
  sessionStorage.setItem("project-s-admin-session", JSON.stringify({
    accessToken: "access-token", idToken: "id-token", expiresAt: Math.floor(Date.now() / 1000) + 3600,
    sub: "admin-one", email: "admin@example.com", groups: ["admin"], role: "admin",
  }));
});
afterEach(() => { vi.unstubAllGlobals(); sessionStorage.clear(); });

it("puts an exact business-data envelope on the selected shared environment route", async () => {
  const fetchMock = vi.fn(async (_url: RequestInfo | URL, _init?: RequestInit) => response({ ...result, dataEnvironment: "live" }));
  vi.stubGlobal("fetch", fetchMock);
  expect(await adminApi.updatePlayerData(config, "live", playerId, "wallet", body)).toEqual({ ...result, dataEnvironment: "live" });
  expect(fetchMock.mock.calls[0][0]).toBe(`https://api.example.com/v1/environments/live/users/${playerId}/data/wallet`);
  expect(fetchMock.mock.calls[0][1]?.method).toBe("PUT");
  expect(JSON.parse(fetchMock.mock.calls[0][1]?.body as string)).toEqual(body);
});

it("supports the legacy development-only route without inferring a live environment", async () => {
  const fetchMock = vi.fn(async (_url: RequestInfo | URL, _init?: RequestInit) => response(result));
  vi.stubGlobal("fetch", fetchMock);
  expect(await adminApi.updatePlayerData({ ...config, portalMode: "dev-only" }, "dev", playerId, "wallet", body))
    .toMatchObject({ dataEnvironment: "dev" });
  expect(fetchMock.mock.calls[0][0]).toBe(`https://api.example.com/v1/users/${playerId}/data/wallet`);
  expect(() => adminApi.updatePlayerData({ ...config, portalMode: "dev-only" }, "live", playerId, "wallet", body))
    .toThrow("라이브 서버가 연결되지 않았습니다");
  expect(fetchMock).toHaveBeenCalledTimes(1);
});

it.each([[undefined, "DATA_ENVIRONMENT_MISSING"], ["live", "DATA_ENVIRONMENT_MISMATCH"]])(
  "rejects a mutation acknowledgement from an unverified environment (%s)", async (environment, code) => {
    vi.stubGlobal("fetch", vi.fn(async () => response({ ...result, dataEnvironment: environment })));
    await expect(adminApi.updatePlayerData(config, "dev", playerId, "wallet", body)).rejects.toMatchObject({ code });
  },
);

it("preserves backend field validation messages for the editor", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => response({ error: "PLAYER_DATA_INVALID", message: "wallet.gold must be a nonnegative integer" }, 400)));
  await expect(adminApi.updatePlayerData(config, "dev", playerId, "wallet", body))
    .rejects.toMatchObject({ code: "PLAYER_DATA_INVALID", message: "wallet.gold must be a nonnegative integer" });
});

it("provides an actionable conflict message when the server sends only an error code", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => response({ error: "PLAYER_DATA_VERSION_CONFLICT" }, 409)));
  await expect(adminApi.updatePlayerData(config, "dev", playerId, "wallet", body))
    .rejects.toMatchObject({ code: "PLAYER_DATA_VERSION_CONFLICT", message: expect.stringContaining("최신 원본") });
});

it("accepts only supported sections with versioned object edit values", () => {
  expect(EditablePlayerDataSchema.parse({ wallet: { version: 4, value: { gold: 10 } } })).toEqual({ wallet: { version: 4, value: { gold: 10 } } });
  expect(EditablePlayerDataSchema.safeParse({ activeRun: { version: 4, value: {} } }).success).toBe(false);
  expect(EditablePlayerDataSchema.safeParse({ wallet: { version: -1, value: {} } }).success).toBe(false);
  expect(EditablePlayerDataSchema.safeParse({ wallet: { version: 4, value: [] } }).success).toBe(false);
});
