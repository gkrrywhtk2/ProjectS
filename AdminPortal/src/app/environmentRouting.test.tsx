import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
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

it("opens the live tab and clearly marks a read-only live connection", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => response(userList("live"))));
  render(<RuntimeConfigProvider value={{ ...config, liveReadOnly: true }}>
    <MemoryRouter initialEntries={["/live/users"]}><App /></MemoryRouter>
  </RuntimeConfigProvider>);
  await screen.findByRole("link", { name: "Live player" });
  expect(screen.getByText("라이브 데이터 조회 전용: 변경 기능은 준비 중입니다.")).toBeInTheDocument();
  expect(screen.getByRole("link", { name: /라이브/ })).toHaveAttribute("href", "/live");
  expect(screen.queryByRole("link", { name: "발송" })).not.toBeInTheDocument();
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
      dailyLogin: {
        version: 0, nextDay: 1, lastClaimDayKey: "", serverDayKey: "2026-10-07",
        claimable: true, updatedAt: null, hasRecord: false,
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
  expect(screen.getByText("조회만 가능합니다. 출석 상태 수정은 admin 역할이 필요합니다.")).toBeInTheDocument();
  expect(fetchMock.mock.calls[0][0]).toContain(`/v1/users/${playerId}`);
});

it("lets an admin restore a player's claimable day with a reason", async () => {
  const rescuePlayerId = "e09ad4e2-3d3d-4ee0-b86b-5d35395347d0";
  sessionStorage.setItem("project-s-admin-session", JSON.stringify({
    accessToken: "test-access-token", idToken: "test-id-token",
    expiresAt: Math.floor(Date.now() / 1000) + 3600,
    sub: "admin-one", email: "admin@example.com", groups: ["admin"], role: "admin",
  }));
  const base = {
    version: 2, nextDay: 3, lastClaimDayKey: "2026-10-07", serverDayKey: "2026-10-07",
    claimable: false, updatedAt: 1, hasRecord: true,
  };
  const fetchMock = vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) => {
    if (init?.method === "PUT") return response({
      dataEnvironment: "dev",
      dailyLogin: { ...base, version: 3, nextDay: 2, lastClaimDayKey: "2026-10-06", claimable: true },
      replayed: false,
    });
    if (String(_input).includes("/runes?")) return response({ dataEnvironment: "dev", items: [], nextCursor: null });
    return response({
      dataEnvironment: "dev",
      player: {
        playerId: rescuePlayerId, displayName: "Rescue player", accountStatus: "ACTIVE",
        storageMode: "SERVER_ONLY_V1", newPlayerBaselineVersion: 1, createdAt: 1,
        firstLogin: { platform: "iOS", at: 1 },
        lastLogin: { platform: "iOS", clientVersion: "1.0.0", clientBuild: 1,
          environment: "dev", deviceModel: "Unknown", region: "KR", at: 1 },
      },
      economy: { wallet: {}, resources: {}, heroes: {}, skills: {}, stages: {},
        activeStageRun: null, box: {}, runeSummary: {} },
      dailyLogin: base,
    });
  });
  vi.stubGlobal("fetch", fetchMock);

  render(<RuntimeConfigProvider value={config}>
    <MemoryRouter initialEntries={[`/dev/users/${rescuePlayerId}`]}><App /></MemoryRouter>
  </RuntimeConfigProvider>);

  await screen.findByRole("heading", { name: "Rescue player" });
  fireEvent.change(screen.getByLabelText("다음 수령 일차"), { target: { value: "2" } });
  fireEvent.click(screen.getByRole("button", { name: "오늘 다시 수령 가능하게" }));
  fireEvent.change(screen.getByLabelText("수정 사유 (선택)"), {
    target: { value: "Client bug prevented the player from claiming" },
  });
  fireEvent.click(screen.getByRole("button", { name: "출석 상태 적용" }));

  await waitFor(() => expect(fetchMock.mock.calls.some(([, init]) => init?.method === "PUT")).toBe(true));
  const [url, init] = fetchMock.mock.calls.find(([, request]) => request?.method === "PUT")!;
  expect(String(url)).toContain(`/v1/environments/dev/users/${rescuePlayerId}/daily-login`);
  expect(JSON.parse(String(init?.body))).toMatchObject({
    expectedVersion: 2, nextDay: 2, lastClaimDayKey: "2026-10-06",
    reason: "Client bug prevented the player from claiming",
  });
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
      dailyLogin: {
        version: 2, nextDay: 3, lastClaimDayKey: "2026-10-06", serverDayKey: "2026-10-07",
        claimable: true, updatedAt: 1, hasRecord: true,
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
  expect(fetchMock.mock.calls.some(([url]) => String(url).includes("/google-purchases"))).toBe(false);
});

it("shows read-only live Google purchase history to an operator", async () => {
  sessionStorage.setItem("project-s-admin-session", JSON.stringify({
    accessToken: "test-access-token", idToken: "test-id-token", expiresAt: Math.floor(Date.now() / 1000) + 3600,
    sub: "operator-one", email: "operator@example.com", groups: ["operator"], role: "operator",
  }));
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    if (url.includes("/google-purchases?")) return response({ dataEnvironment: "live", nextCursor: null, items: [{
      orderId: "GPA.1111-2222", productId: "projects.gems.handful", gems: 120,
      testPurchase: true, status: "REVOKED", consumeStatus: "CONSUMED", grantedAt: 1000, revokedAt: 2000,
    }, {
      packageName: "com.komopirates.shootshoothero", orderId: "GPA.3333-4444",
      productId: "projects.gems.handful", gems: 120, testPurchase: false,
      status: "GRANTED", consumeStatus: "CONSUMED", grantedAt: 3000, revokedAt: null,
    }] });
    if (url.includes("/runes?")) return response({ dataEnvironment: "live", items: [], nextCursor: null });
    return response({ dataEnvironment: "live", player: { playerId, displayName: "Live player", accountStatus: "ACTIVE",
      storageMode: "SERVER_ONLY_V1", newPlayerBaselineVersion: 1, createdAt: 1,
      firstLogin: { platform: "Android", at: 1 },
      lastLogin: { platform: "Android", clientVersion: "1.0.0", clientBuild: 1, environment: "live",
        deviceModel: "Unknown", region: "KR", at: 1 } },
      economy: { wallet: { gem: -100, gemVersion: 3 }, resources: {}, heroes: {}, skills: {}, stages: {},
        activeStageRun: null, box: {}, runeSummary: {} },
      dailyLogin: { version: 0, nextDay: 1, lastClaimDayKey: "", serverDayKey: "2026-10-07",
        claimable: true, updatedAt: null, hasRecord: false } });
  });
  vi.stubGlobal("fetch", fetchMock);
  render(<RuntimeConfigProvider value={config}>
    <MemoryRouter initialEntries={[`/live/users/${playerId}`]}><App /></MemoryRouter>
  </RuntimeConfigProvider>);
  expect(await screen.findByText("GPA.1111-2222")).toBeInTheDocument();
  expect(screen.getByRole("heading", { name: "Google Play 구매 내역" })).toBeInTheDocument();
  expect(screen.getByText("환불·취소")).toBeInTheDocument();
  expect(screen.getByText("com.komopirates.shootshoothero")).toBeInTheDocument();
  expect(screen.getByText("미확인")).toBeInTheDocument();
  expect(screen.getByText("테스트")).toBeInTheDocument();
  expect(screen.queryByRole("button", { name: /환불/ })).not.toBeInTheDocument();
});

it("keeps only internal dev/live paths for the login return", () => {
  expect(safeAdminPath(`/live/users/${playerId}`)).toBe(`/live/users/${playerId}`);
  expect(safeAdminPath("https://other.example.com/live/users")).toBe("/dev");
});
