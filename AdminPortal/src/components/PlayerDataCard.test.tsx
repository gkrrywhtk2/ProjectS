import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { AdminApiError } from "../api/client";
import { adminApi } from "../api/queries";
import { AdminEnvironmentRoute } from "../app/AdminEnvironmentContext";
import { RuntimeConfigProvider, type RuntimeConfig } from "../app/runtimeConfig";
import { AuthProvider } from "../auth/AuthContext";
import type { AdminRole } from "../auth/authClient";
import { UserDetailPage } from "../pages/UserDetailPage";

const playerId = "c392e8b7-c03e-4374-a0db-c383230e0e5a";
const config: RuntimeConfig = {
  apiBaseUrl: "https://api.example.com", cognitoDomain: "https://login.example.com",
  clientId: "admin-client", userPoolId: "ap-northeast-2_example", region: "ap-northeast-2",
  redirectUri: "https://admin.example.com/auth/callback", logoutUri: "https://admin.example.com/login",
};
const changeReason = "Restore missing quest rewards";

function detail(version = 4, gold = 10): Awaited<ReturnType<typeof adminApi.player>> {
  return {
    dataEnvironment: "dev",
    dailyLogin: { version: 0, nextDay: 1, lastClaimDayKey: "", serverDayKey: "2026-10-25",
      claimable: true, updatedAt: null, hasRecord: false },
    player: { playerId, displayName: "Test player", accountStatus: "ACTIVE", storageMode: "SERVER_ONLY_V1",
      newPlayerBaselineVersion: 2, createdAt: 1, firstLogin: { platform: "iOS", at: 1 },
      lastLogin: { platform: "iOS", clientVersion: "1.0.0", clientBuild: 1, environment: "dev",
        deviceModel: "Unknown", region: "KR", at: 1 } },
    economy: { wallet: { gold, gem: 2, displayedMetadata: "summary only" }, resources: {}, heroes: {},
      skills: {}, stages: {}, activeStageRun: null, box: {}, runeSummary: { total: 0 } },
    editableData: { wallet: { version, value: { gold, gem: 2 } },
      profile: { version, value: { displayName: "Test player" } },
      progression: { version, value: { level: 3, exp: 40 } } },
  };
}

function mount(role: AdminRole = "admin") {
  sessionStorage.setItem("project-s-admin-session", JSON.stringify({
    accessToken: "access-token", idToken: "id-token", expiresAt: Math.floor(Date.now() / 1000) + 3600,
    sub: "admin-one", email: "admin@example.com", groups: [role], role,
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(<RuntimeConfigProvider value={config}><QueryClientProvider client={client}><AuthProvider>
    <MemoryRouter initialEntries={[`/dev/users/${playerId}`]}><Routes>
      <Route path="/:environment" element={<AdminEnvironmentRoute />}>
        <Route path="users/:playerId" element={<UserDetailPage />} />
      </Route>
    </Routes></MemoryRouter>
  </AuthProvider></QueryClientProvider></RuntimeConfigProvider>);
  return client;
}

async function editWallet(json = '{"gold":30,"gem":2}', reason = changeReason) {
  fireEvent.click(await screen.findByRole("button", { name: "Wallet JSON 수정" }));
  fireEvent.change(screen.getByLabelText("Wallet JSON"), { target: { value: json } });
  fireEvent.change(screen.getByLabelText("Wallet 수정 사유 (선택)"), { target: { value: reason } });
}

beforeEach(() => {
  sessionStorage.clear();
  vi.spyOn(adminApi, "player").mockResolvedValue(detail());
  vi.spyOn(adminApi, "runes").mockResolvedValue({ dataEnvironment: "dev", items: [], nextCursor: null });
});

afterEach(() => { cleanup(); vi.restoreAllMocks(); sessionStorage.clear(); });

it.each(["viewer", "operator"] as const)("keeps every editable business section read-only for %s", async (role) => {
  const mutation = vi.spyOn(adminApi, "updatePlayerData");
  mount(role);
  await screen.findByRole("heading", { name: "Test player" });
  expect(screen.queryByRole("button", { name: /JSON 수정/ })).not.toBeInTheDocument();
  expect(screen.queryByRole("textbox", { name: /JSON/ })).not.toBeInTheDocument();
  expect(within(screen.getByRole("article", { name: "Player Progression 데이터" })).getByText("조회 전용")).toBeInTheDocument();
  expect(mutation).not.toHaveBeenCalled();
});

it("opens only authoritative business data, and does not offer derived state editing", async () => {
  mount();
  fireEvent.click(await screen.findByRole("button", { name: "Wallet JSON 수정" }));
  expect(JSON.parse((screen.getByLabelText("Wallet JSON") as HTMLTextAreaElement).value)).toEqual({ gold: 10, gem: 2 });
  expect(screen.getByText(/수정 원본 v4/)).toBeInTheDocument();
  expect(screen.queryByRole("button", { name: "Rune Summary JSON 수정" })).not.toBeInTheDocument();
  expect(screen.queryByRole("button", { name: "Active Run JSON 수정" })).not.toBeInTheDocument();
  expect(screen.queryByRole("button", { name: "Resource State JSON 수정" })).not.toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Profile Data JSON 수정" })).toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Player Progression JSON 수정" })).toBeInTheDocument();
});

it.each([
  ["{", changeReason, "JSON 형식이 올바르지 않습니다"],
  ["[]", changeReason, "JSON 최상위 값은 객체"],
  ["null", changeReason, "JSON 최상위 값은 객체"],
])("rejects invalid editor input without contacting the mutation API (%s)", async (json, reason, error) => {
  const mutation = vi.spyOn(adminApi, "updatePlayerData");
  mount();
  await editWallet(json, reason);
  fireEvent.click(screen.getByRole("button", { name: "Wallet 저장" }));
  expect(screen.getByRole("alert")).toHaveTextContent(error);
  expect(mutation).not.toHaveBeenCalled();
});

it("sends versioned business data and refreshes both detail and rune queries after save", async () => {
  const mutation = vi.spyOn(adminApi, "updatePlayerData").mockImplementation(async () => {
    vi.mocked(adminApi.player).mockResolvedValue(detail(5, 30));
    return { dataEnvironment: "dev", playerId, section: "wallet", version: 5,
      auditEventId: "audit-1", changedAt: 1, replayed: false };
  });
  mount();
  await editWallet(undefined, `  ${changeReason}  `);
  await waitFor(() => expect(adminApi.runes).toHaveBeenCalledTimes(1));
  fireEvent.click(screen.getByRole("button", { name: "Wallet 저장" }));
  await screen.findByText("Wallet 저장 완료.", { exact: false });
  expect(mutation).toHaveBeenCalledWith(config, "dev", playerId, "wallet", {
    requestId: expect.stringMatching(/^[a-f0-9-]{36}$/), expectedVersion: 4,
    reason: changeReason, value: { gold: 30, gem: 2 },
  });
  expect(adminApi.player).toHaveBeenCalledTimes(2);
  expect(adminApi.runes).toHaveBeenCalledTimes(2);
  expect(screen.queryByRole("textbox", { name: "Wallet JSON" })).not.toBeInTheDocument();
  expect(within(screen.getByRole("article", { name: "Wallet 데이터" })).getByText(/"gold": 30/)).toBeInTheDocument();
});

it("keeps the same idempotency key when explicitly retrying an unchanged failed request", async () => {
  const mutation = vi.spyOn(adminApi, "updatePlayerData").mockRejectedValue(new Error("Connection lost after commit"));
  mount();
  await editWallet();
  fireEvent.click(screen.getByRole("button", { name: "Wallet 저장" }));
  await screen.findByRole("alert");
  fireEvent.click(screen.getByRole("button", { name: "Wallet 저장" }));
  await waitFor(() => expect(mutation).toHaveBeenCalledTimes(2));
  expect(mutation.mock.calls[1][4]).toEqual(mutation.mock.calls[0][4]);
  fireEvent.change(screen.getByLabelText("Wallet JSON"), { target: { value: '{"gold":31,"gem":2}' } });
  await waitFor(() => expect(screen.getByRole("button", { name: "Wallet 저장" })).toBeEnabled());
  fireEvent.click(screen.getByRole("button", { name: "Wallet 저장" }));
  await waitFor(() => expect(mutation).toHaveBeenCalledTimes(3));
  expect(mutation.mock.calls[2][4].requestId).not.toBe(mutation.mock.calls[0][4].requestId);
});

it("preserves a rejected draft and exposes the exact server reason, then loads the new version explicitly", async () => {
  const message = "Wallet version changed from 4 to 6";
  const mutation = vi.spyOn(adminApi, "updatePlayerData").mockRejectedValue(new AdminApiError(409, "PLAYER_DATA_VERSION_CONFLICT", message));
  mount();
  await editWallet();
  fireEvent.click(screen.getByRole("button", { name: "Wallet 저장" }));
  expect(await screen.findByRole("alert")).toHaveTextContent(message);
  expect(screen.getByLabelText("Wallet JSON")).toHaveValue('{"gold":30,"gem":2}');
  vi.mocked(adminApi.player).mockResolvedValue(detail(6, 90));
  fireEvent.click(screen.getByRole("button", { name: "최신 원본 불러오기" }));
  await waitFor(() => expect(screen.getByText(/수정 원본 v6/)).toBeInTheDocument());
  expect(JSON.parse((screen.getByLabelText("Wallet JSON") as HTMLTextAreaElement).value)).toEqual({ gold: 90, gem: 2 });
  expect(screen.getByLabelText("Wallet 수정 사유 (선택)")).toHaveValue("");
  expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  expect(mutation).toHaveBeenCalledTimes(1);
});


it.each(["", "복구"])("saves wallet changes with an optional short audit note (%s)", async (reason) => {
  const mutation = vi.spyOn(adminApi, "updatePlayerData").mockResolvedValue({
    dataEnvironment: "dev", playerId, section: "wallet", version: 5,
    auditEventId: "audit-optional", changedAt: 1, replayed: false,
  });
  mount();
  await editWallet(undefined, reason);
  fireEvent.click(screen.getByRole("button", { name: "Wallet 저장" }));
  await waitFor(() => expect(mutation).toHaveBeenCalledWith(config, "dev", playerId, "wallet",
    expect.objectContaining({ reason, value: { gold: 30, gem: 2 } })));
});
