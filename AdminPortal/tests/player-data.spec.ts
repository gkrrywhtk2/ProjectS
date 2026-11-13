import { expect, test, type Page } from "@playwright/test";
import { resolve } from "node:path";
import { readFileSync } from "node:fs";

const playerId = "c392e8b7-c03e-4374-a0db-c383230e0e5a";
const reason = "고객 문의 확인 후 누락된 골드 보상 복구";
const cors = { "Access-Control-Allow-Origin": "*" };

async function mockPortal(page: Page, role: "admin" | "viewer" | "operator" = "admin") {
  await page.addInitScript((sessionRole) => {
    sessionStorage.setItem("project-s-admin-session", JSON.stringify({
      accessToken: "test-access-token", idToken: "test-id-token",
      expiresAt: Math.floor(Date.now() / 1000) + 3600,
      sub: `${sessionRole}-one`, email: `${sessionRole}@example.com`,
      groups: [sessionRole], role: sessionRole,
    }));
  }, role);
  await page.route("**/runtime-config.json", (route) => route.fulfill({
    status: 200, contentType: "application/json", body: JSON.stringify({
      apiBaseUrl: "http://localhost:3000", cognitoDomain: "https://login.example.com",
      clientId: "test-client", userPoolId: "ap-northeast-2_example", region: "ap-northeast-2",
      redirectUri: "http://127.0.0.1:4173/auth/callback", logoutUri: "http://127.0.0.1:4173/login",
      portalMode: "shared",
    }),
  }));
  const state = {
    dev: { version: 4, value: { gold: 10, gem: 2 } },
    live: { version: 8, value: { gold: 20, gem: 5 } },
    writes: [] as { environment: string; body: Record<string, unknown> }[],
    conflict: false,
  };
  const serviceControl = {
    version: 1, mode: "OPEN", message: { ko: "", en: "" }, retryAfterSeconds: 0,
    minimumClientBuilds: Object.fromEntries(["iOS", "Android", "macOS"].map((platform) =>
      [platform, { minimumVersion: "1.0.0", minimumBuild: 1, storeUrl: "" }])),
    settlementGraceEndsAt: null, updatedAt: 1,
  };
  await page.route("http://localhost:3000/v1/environments/**", async (route) => {
    const request = route.request();
    if (request.method() === "OPTIONS") {
      await route.fulfill({ status: 204, headers: { ...cors,
        "Access-Control-Allow-Methods": "GET, PUT, OPTIONS",
        "Access-Control-Allow-Headers": "Authorization, Content-Type" } });
      return;
    }
    const url = new URL(request.url());
    const [, environment, path] = url.pathname.match(/^\/v1\/environments\/(dev|live)(.*)$/)!;
    const dataEnvironment = environment as "dev" | "live";
    const wallet = state[dataEnvironment];
    const displayName = environment === "dev" ? "Dev test player" : "Live test player";
    const linkedProviders = environment === "dev" ? ["apple", "google"] : [];
    let body: unknown;
    if (request.method() === "PUT" && path === `/users/${playerId}/data/wallet`) {
      const payload = request.postDataJSON() as Record<string, unknown>;
      state.writes.push({ environment, body: payload });
      if (state.conflict) {
        state.conflict = false;
        wallet.version += 1;
        wallet.value = { gold: 77, gem: 2 };
        await route.fulfill({ status: 409, contentType: "application/json", headers: cors,
          body: JSON.stringify({ error: "PLAYER_DATA_VERSION_CONFLICT", message: "Player data changed; reload before saving." }) });
        return;
      }
      wallet.value = payload.value as typeof wallet.value;
      wallet.version += 1;
      body = { dataEnvironment, playerId, section: "wallet", version: wallet.version,
        auditEventId: "audit-wallet-test", changedAt: 1_792_900_000, replayed: false };
    } else if (path === `/users/${playerId}`) {
      body = {
        dataEnvironment,
        dailyLogin: { version: 0, nextDay: 1, lastClaimDayKey: "", serverDayKey: "2026-10-25",
          claimable: true, updatedAt: null, hasRecord: false },
        player: { playerId, displayName, languageCode: "ko", accountStatus: "ACTIVE",
          linkedProviders,
          storageMode: "SERVER_ONLY_V1", newPlayerBaselineVersion: 1, createdAt: 1,
          firstLogin: { platform: "iOS", at: 1 },
          lastLogin: { platform: "iOS", clientVersion: "1.0.0", clientBuild: 1,
            environment: "dev", deviceModel: "Test device", region: "KR", at: 1 } },
        economy: { wallet: { version: wallet.version, ...wallet.value }, resources: {}, heroes: {},
          skills: {}, stages: {}, activeStageRun: null, box: {}, runeSummary: {} },
        editableData: {
          profile: { version: 2, value: { displayName, languageCode: "ko", countryCode: "KR",
            equippedProfileIconId: "", tutorialComplete: true, highestCombatPower: 100,
            unlockedProfileIconIds: [] } },
          progression: { version: 3, value: { level: 5, exp: 50 } },
          wallet,
          resources: { version: 1, value: { normalKey: 1, epicKey: 0, dungeonKey: 2, energy: 30 } },
          heroes: { version: 1, value: { selectedHeroId: "hero1", heroes: [] } },
          skills: { version: 1, value: { skills: [] } },
          stages: { version: 1, value: { stages: [] } },
          box: { version: 1, value: { level: 1, selectedSkinId: "4000", skins: [] } },
        },
      };
    } else if (path === `/users/${playerId}/runes`) {
      body = { dataEnvironment, items: [], nextCursor: null };
    } else if (path === "/users") {
      body = { dataEnvironment, items: [{ playerId, displayName, accountStatus: "ACTIVE", linkedProviders }],
        nextCursor: null, indexedPlayerCount: 1 };
    } else if (path === "/dashboard") {
      body = { dataEnvironment, serviceControl, indexedPlayerCount: 1, recentPlayers: [] };
    } else if (path === "/audit") {
      body = { items: [{ eventId: "audit-wallet-test", eventType: "PLAYER_DATA_ADJUSTED",
        actorSub: "admin-one", actorUsername: "admin@example.com", requestId: state.writes[0]?.body.requestId,
        target: { type: "PLAYER_DATA", id: playerId, section: "wallet" }, reason,
        before: { version: 4, value: { gold: 10, gem: 2 } }, after: wallet, createdAt: 1_792_900_000 }], nextCursor: null };
    } else {
      throw new Error(`Unexpected admin test API: ${request.method()} ${url.pathname}`);
    }
    await route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  });
  return state;
}

test("shows account links in the player list and profile", async ({ page }) => {
  await mockPortal(page, "viewer");
  await page.goto("/dev/users");
  await expect(page.getByRole("cell", { name: "Apple 연동 · Google 연동", exact: true })).toBeVisible();
  await page.getByRole("link", { name: "Dev test player", exact: true }).click();
  await expect(page.getByText("Apple 연동 · Google 연동", { exact: true })).toBeVisible();
  await page.goto("/live/users");
  await expect(page.getByRole("cell", { name: "게스트", exact: true })).toBeVisible();
});

test("admin edits versioned JSON and sees the fresh server value", async ({ page }) => {
  const state = await mockPortal(page);
  await page.setViewportSize({ width: 1440, height: 1080 });
  await page.goto(`/dev/users/${playerId}`);
  await page.getByRole("button", { name: "Wallet JSON 수정", exact: true }).click();
  const form = page.getByRole("form", { name: "Wallet 데이터 수정", exact: true });
  await form.getByLabel("Wallet JSON", { exact: true }).fill(JSON.stringify({ gold: 250, gem: 2 }, null, 2));
  await form.getByLabel("Wallet 수정 사유 (선택)", { exact: true }).fill(reason);
  await expect(form).toContainText("수정 원본 v4");
  await page.getByRole("article", { name: "Wallet 데이터", exact: true }).scrollIntoViewIfNeeded();
  await page.screenshot({ path: resolve("../Docs/Previews/AdminPlayerDataEditor.png") });
  await form.getByRole("button", { name: "Wallet 저장", exact: true }).click();
  await expect(page.getByRole("article", { name: "Wallet 데이터", exact: true }))
    .toContainText('"gold": 250');
  await expect(form).toHaveCount(0);
  await expect(page.getByText("Wallet 저장 완료.")).toBeVisible();
  expect(state.writes).toHaveLength(1);
  expect(state.writes[0]).toMatchObject({ environment: "dev", body: {
    expectedVersion: 4, reason, value: { gold: 250, gem: 2 },
  } });
  expect(state.writes[0].body.requestId).toMatch(/^[0-9a-f-]{36}$/);
  await page.getByRole("link", { name: "감사 로그 보기 →", exact: true }).click();
  await expect(page.getByText("플레이어 데이터 보정", { exact: true })).toBeVisible();
  await expect(page.getByLabel("운영자 ID (Actor sub) 필터", { exact: true })).toBeVisible();
  await page.getByRole("link", { name: playerId, exact: true }).click();
  await page.getByRole("button", { name: "Wallet JSON 수정", exact: true }).click();
  await expect(page.getByLabel("Wallet JSON", { exact: true })).toHaveValue(/"gold": 250/);
  await expect(page.getByRole("form", { name: "Wallet 데이터 수정", exact: true })).toContainText("수정 원본 v5");
});

for (const role of ["viewer", "operator"] as const) {
  test(`${role} can inspect data but cannot edit JSON`, async ({ page }) => {
    const state = await mockPortal(page, role);
    await page.goto(`/dev/users/${playerId}`);
    const wallet = page.getByRole("article", { name: "Wallet 데이터", exact: true });
    await expect(wallet).toContainText('"gold": 10');
    await expect(wallet).toContainText("조회 전용");
    await expect(page.getByRole("button", { name: /JSON 수정/ })).toHaveCount(0);
    await expect(page.getByRole("textbox")).toHaveCount(0);
    expect(state.writes).toHaveLength(0);
  });
}

test("invalid JSON stays local and a version conflict preserves the draft until refresh", async ({ page }) => {
  const state = await mockPortal(page);
  state.conflict = true;
  await page.goto(`/dev/users/${playerId}`);
  await page.getByRole("button", { name: "Wallet JSON 수정", exact: true }).click();
  const form = page.getByRole("form", { name: "Wallet 데이터 수정", exact: true });
  const json = form.getByLabel("Wallet JSON", { exact: true });
  await json.fill('{"gold":');
  await form.getByLabel("Wallet 수정 사유 (선택)", { exact: true }).fill(reason);
  await form.getByRole("button", { name: "Wallet 저장", exact: true }).click();
  await expect(form.getByRole("alert")).toContainText("JSON 형식이 올바르지 않습니다");
  expect(state.writes).toHaveLength(0);
  await json.fill('{"gold":999,"gem":2}');
  await form.getByRole("button", { name: "Wallet 저장", exact: true }).click();
  await expect(form.getByRole("alert")).toContainText("Player data changed");
  await expect(json).toHaveValue('{"gold":999,"gem":2}');
  await form.getByRole("button", { name: "최신 원본 불러오기", exact: true }).click();
  await expect(json).toHaveValue(/"gold": 77/);
  await expect(form).toContainText("수정 원본 v5");
  await expect(form.getByLabel("Wallet 수정 사유 (선택)", { exact: true })).toHaveValue("");
  expect(state.writes).toHaveLength(1);
});

test("switching server discards unsaved JSON and opens that server's own version", async ({ page }) => {
  const state = await mockPortal(page);
  await page.goto(`/dev/users/${playerId}`);
  await page.getByRole("button", { name: "Wallet JSON 수정", exact: true }).click();
  await page.getByLabel("Wallet JSON", { exact: true }).fill('{"gold":999,"gem":2}');
  await page.getByLabel("Wallet 수정 사유 (선택)", { exact: true }).fill(reason);
  await page.getByRole("navigation", { name: "데이터 서버 선택", exact: true })
    .getByRole("link", { name: "라이브 LIVE", exact: true }).click();
  await page.getByRole("navigation", { name: "관리자 메뉴", exact: true })
    .getByRole("link", { name: "유저", exact: true }).click();
  await page.getByRole("link", { name: "Live test player", exact: true }).click();
  await expect(page).toHaveURL(new RegExp(`/live/users/${playerId}$`));
  await expect(page.getByRole("form", { name: "Wallet 데이터 수정", exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "Wallet JSON 수정", exact: true }).click();
  await expect(page.getByLabel("Wallet JSON", { exact: true })).toHaveValue(/"gold": 20/);
  await expect(page.getByLabel("Wallet 수정 사유 (선택)", { exact: true })).toHaveValue("");
  await expect(page.getByRole("form", { name: "Wallet 데이터 수정", exact: true })).toContainText("수정 원본 v8");
  expect(state.writes).toHaveLength(0);
});

test("admin can save without entering an audit note", async ({ page }) => {
  const state = await mockPortal(page);
  await page.goto(`/dev/users/${playerId}`);
  await page.getByRole("button", { name: "Wallet JSON 수정", exact: true }).click();
  const form = page.getByRole("form", { name: "Wallet 데이터 수정", exact: true });
  await form.getByLabel("Wallet JSON", { exact: true }).fill('{"gold":123,"gem":2}');
  await expect(form.getByLabel("Wallet 수정 사유 (선택)")).toHaveValue("");
  await form.getByRole("button", { name: "Wallet 저장", exact: true }).click();
  await expect(page.getByText("Wallet 저장 완료.")).toBeVisible();
  expect(state.writes[0]).toMatchObject({ body: { reason: "", value: { gold: 123, gem: 2 } } });
});

test("admin selects an appreciation message and sends codes without an audit note", async ({ page }) => {
  await mockPortal(page);
  let payload: Record<string, unknown> | undefined;
  await page.route("http://localhost:3000/v1/environments/dev/mails**", async route => {
    const request = route.request();
    if (request.method() === "OPTIONS") {
      await route.fulfill({ status: 204, headers: { ...cors, "Access-Control-Allow-Methods": "GET, POST, OPTIONS", "Access-Control-Allow-Headers": "Authorization, Content-Type" } });
      return;
    }
    let body: unknown;
    if (request.method() === "POST") {
      payload = request.postDataJSON();
      body = { dataEnvironment: "dev", mail: { ...payload, playerId, mailId: "1793538000-0123456789abcdef0123456789abcdef", sentAt: Math.floor(Date.now() / 1000),
        title: { ko: "보상 지급", en: "Reward", ja: "報酬" },
        body: { ko: "보상이 도착했습니다.", en: "You have received a reward.", ja: "報酬が届きました。" } }, replayed: false };
    } else if (request.url().includes("/catalog")) {
      const exported = JSON.parse(readFileSync(resolve("../Docs/BackendContent/mail-rewards.v1.json"), "utf8"));
      body = { items: exported.items.map((item: { names: { ko: string } }) => ({ ...item, displayName: item.names.ko })) };
    } else body = { dataEnvironment: "dev", items: [], nextCursor: null };
    await route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  });
  await page.goto(`/dev/mails?playerId=${playerId}`);
  const exported = JSON.parse(readFileSync(resolve("../Docs/BackendContent/mail-rewards.v1.json"), "utf8"));
  const rewards = page.getByLabel("보상 아이템", { exact: true });
  await expect(rewards.locator("option")).toHaveCount(exported.items.length + 1);
  for (const item of exported.items) {
    await expect(rewards.locator(`option[value="${item.itemId}"]`)).toHaveText(item.names.ko);
  }
  await page.getByLabel("보상 아이템", { exact: true }).selectOption({ label: "골드" });
  await page.getByLabel("우편 안내", { exact: true }).selectOption("thanks");
  await expect(page.getByText(/감사의 마음을 담아 선물을 드립니다/)).toBeVisible();
  await page.getByRole("button", { name: "내용 확인", exact: true }).click();
  await expect(page.getByText("골드 × 1", { exact: true })).toBeVisible();
  await page.screenshot({ path: resolve("../Logs/ServerValidationFix-2026-11-14/admin-code-mail.png"), fullPage: true });
  await page.getByRole("button", { name: "우편 발송 확정", exact: true }).click();
  await expect(page.getByText(/발송 완료\./)).toBeVisible();
  expect(payload).toMatchObject({ reason: "", titleCode: "MAIL_GIFT_THANKS", bodyCode: "MAIL_GIFT_THANKS" });
  expect(payload).not.toHaveProperty("title");
  expect(payload).not.toHaveProperty("body");
});
