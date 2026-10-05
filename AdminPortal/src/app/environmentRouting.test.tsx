import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { adminApi } from "../api/queries";
import { RuntimeConfigProvider, type RuntimeConfig } from "./runtimeConfig";
import { safeAdminPath } from "../auth/authClient";
import { App } from "./App";

const playerId = "c392e8b7-c03e-4374-a0db-c383230e0e5a";
const config: RuntimeConfig = {
  apiBaseUrl: "https://api.example.com",
  cognitoDomain: "https://login.example.com",
  clientId: "admin-client",
  userPoolId: "ap-northeast-2_example",
  region: "ap-northeast-2",
  redirectUri: "https://admin.example.com/auth/callback",
  logoutUri: "https://admin.example.com/login",
};
const devOnlyConfig: RuntimeConfig = { ...config, portalMode: "dev-only" };

function userList(dataEnvironment: "dev" | "live") {
  return {
    dataEnvironment,
    items: [{
      playerId,
      displayName: "Live player",
      accountStatus: "ACTIVE",
      lastLoginPlatform: "iOS",
      lastClientEnvironment: "dev",
    }],
    nextCursor: null,
    indexedPlayerCount: 1,
  };
}

function response(body: unknown): Response {
  return {
    ok: true,
    status: 200,
    json: async () => body,
    headers: { get: () => null },
  } as unknown as Response;
}

beforeEach(() => {
  sessionStorage.clear();
  sessionStorage.setItem("project-s-admin-session", JSON.stringify({
    accessToken: "test-access-token",
    idToken: "test-id-token",
    expiresAt: Math.floor(Date.now() / 1000) + 3600,
    sub: "admin-one",
    email: "admin@example.com",
    groups: ["viewer"],
    role: "viewer",
  }));
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

it("shows the server that supplied user data and keeps it in the detail link", async () => {
  const fetchMock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) => response(userList("live")));
  vi.stubGlobal("fetch", fetchMock);

  render(<RuntimeConfigProvider value={config}>
    <MemoryRouter initialEntries={["/live/users"]}><App /></MemoryRouter>
  </RuntimeConfigProvider>);

  const playerLink = await screen.findByRole("link", { name: "Live player" });
  expect(playerLink).toHaveAttribute("href", `/live/users/${playerId}`);
  expect(screen.getAllByText("데이터 서버: 라이브 서버 (LIVE)")).toHaveLength(2);
  expect(screen.queryByText("클라이언트 보고 환경")).not.toBeInTheDocument();
  expect(fetchMock.mock.calls[0][0]).toContain("/v1/environments/live/users");
});

it("rejects user data if the API reports a different server", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => response(userList("dev"))));
  await expect(adminApi.users(config, "live")).rejects.toMatchObject({ code: "DATA_ENVIRONMENT_MISMATCH" });
});

it("labels data from the existing dev-only portal and uses its legacy API path", async () => {
  const { dataEnvironment: _ignored, ...legacyUsers } = userList("dev");
  const fetchMock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) => response(legacyUsers));
  vi.stubGlobal("fetch", fetchMock);

  render(<RuntimeConfigProvider value={devOnlyConfig}>
    <MemoryRouter initialEntries={["/users"]}><App /></MemoryRouter>
  </RuntimeConfigProvider>);

  expect(await screen.findByRole("link", { name: "Live player" })).toHaveAttribute("href", `/dev/users/${playerId}`);
  expect(screen.getAllByText("데이터 서버: 개발 서버 (DEV)")).toHaveLength(2);
  expect(screen.getByText("준비 중")).toBeInTheDocument();
  expect(screen.queryByRole("link", { name: /라이브/ })).not.toBeInTheDocument();
  expect(fetchMock.mock.calls[0][0]).toContain("/v1/users?");
});

it("requires an API data environment in shared portal mode", async () => {
  const { dataEnvironment: _ignored, ...legacyUsers } = userList("dev");
  vi.stubGlobal("fetch", vi.fn(async () => response(legacyUsers)));
  await expect(adminApi.users(config, "dev")).rejects.toMatchObject({ code: "DATA_ENVIRONMENT_MISSING" });
});

it("keeps the existing user detail URL working with a dev server badge", async () => {
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    if (String(input).includes("/runes?")) return response({ items: [], nextCursor: null });
    return response({
      player: {
        playerId,
        displayName: "Dev player",
        accountStatus: "ACTIVE",
        storageMode: "SERVER_ONLY_V1",
        newPlayerBaselineVersion: 1,
        createdAt: 1,
        firstLogin: { platform: "iOS", at: 1 },
        lastLogin: {
          platform: "iOS", clientVersion: "1.0.0", clientBuild: 1,
          environment: "live", deviceModel: "Unknown", region: "Unknown", at: 1,
        },
      },
      economy: {
        wallet: {}, resources: {}, heroes: {}, skills: {}, stages: {},
        activeStageRun: null, box: {}, runeSummary: {},
      },
    });
  });
  vi.stubGlobal("fetch", fetchMock);

  render(<RuntimeConfigProvider value={devOnlyConfig}>
    <MemoryRouter initialEntries={[`/users/${playerId}`]}><App /></MemoryRouter>
  </RuntimeConfigProvider>);

  expect(await screen.findByRole("heading", { name: "Dev player" })).toBeInTheDocument();
  expect(screen.getAllByText("데이터 서버: 개발 서버 (DEV)")).toHaveLength(2);
  expect(screen.getByText("클라이언트 보고 환경").nextElementSibling).toHaveTextContent("live");
  expect(fetchMock.mock.calls[0][0]).toContain(`/v1/users/${playerId}`);
});

it("identifies the live data server separately from the client's reported environment", async () => {
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    if (url.includes("/runes?")) {
      return response({ dataEnvironment: "live", items: [], nextCursor: null });
    }
    return response({
      dataEnvironment: "live",
      player: {
        playerId,
        displayName: "Live player",
        accountStatus: "ACTIVE",
        storageMode: "SERVER_ONLY_V1",
        newPlayerBaselineVersion: 1,
        createdAt: 1,
        firstLogin: { platform: "iOS", at: 1 },
        lastLogin: {
          platform: "iOS",
          clientVersion: "1.0.0",
          clientBuild: 1,
          environment: "dev",
          deviceModel: "Unknown",
          region: "Unknown",
          at: 1,
        },
      },
      economy: {
        wallet: {}, resources: {}, heroes: {}, skills: {}, stages: {},
        activeStageRun: null, box: {}, runeSummary: {},
      },
    });
  });
  vi.stubGlobal("fetch", fetchMock);

  render(<RuntimeConfigProvider value={config}>
    <MemoryRouter initialEntries={[`/live/users/${playerId}`]}><App /></MemoryRouter>
  </RuntimeConfigProvider>);

  await screen.findByRole("heading", { name: "Live player" });
  expect(screen.getAllByText("데이터 서버: 라이브 서버 (LIVE)")).toHaveLength(2);
  expect(screen.getByText("클라이언트 보고 환경").nextElementSibling).toHaveTextContent("dev");
  for (const link of screen.getAllByRole("link", { name: "유저" })) {
    expect(link).toHaveAttribute("href", "/live/users");
  }
});

it("keeps only internal dev/live paths for the login return", () => {
  expect(safeAdminPath(`/live/users/${playerId}`)).toBe(`/live/users/${playerId}`);
  expect(safeAdminPath("https://other.example.com/live/users")).toBe("/dev");
});
