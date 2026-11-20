import { expect, test } from "@playwright/test";

const playerId = "c392e8b7-c03e-4374-a0db-c383230e0e5a";

test("operator can inspect and paginate live purchase history without issuing a refund", async ({ page }, testInfo) => {
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.addInitScript(() => {
    sessionStorage.setItem("project-s-admin-session", JSON.stringify({
      accessToken: "test-token", idToken: "test-token", expiresAt: Math.floor(Date.now() / 1000) + 3600,
      sub: "operator-one", email: "operator@example.com", groups: ["operator"], role: "operator",
    }));
  });
  await page.route("**/runtime-config.json", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({
      apiBaseUrl: "http://localhost:3000", cognitoDomain: "https://login.example.com", clientId: "test-client",
      userPoolId: "ap-northeast-2_example", region: "ap-northeast-2",
      redirectUri: "http://localhost:5173/auth/callback", logoutUri: "http://localhost:5173/login",
    }) });
  });
  const methods: string[] = [];
  await page.route("http://localhost:3000/v1/environments/live/users/**", async (route) => {
    const request = route.request();
    methods.push(request.method());
    const url = new URL(request.url());
    let body: unknown;
    if (url.pathname.endsWith("/google-purchases")) {
      const second = url.searchParams.get("cursor") === "page-2";
      body = { dataEnvironment: "live", nextCursor: second ? null : "page-2", items: [{
        productId: second ? "projects.gems.pouch" : "projects.gems.handful", gems: second ? 330 : 120,
        testPurchase: false, orderId: second ? "GPA.2222-2222-2222-22222" : "GPA.1111-1111-1111-11111",
        status: second ? "GRANTED" : "REVOKED", consumeStatus: "CONSUMED", grantedAt: 1790000000,
        revokedAt: second ? null : 1790005000,
      }] };
    } else if (url.pathname.endsWith("/runes")) {
      body = { dataEnvironment: "live", items: [], nextCursor: null };
    } else {
      body = { dataEnvironment: "live", player: { playerId, displayName: "테스트 플레이어", accountStatus: "ACTIVE",
        storageMode: "SERVER_ONLY_V1", newPlayerBaselineVersion: 1, createdAt: 1,
        firstLogin: { platform: "Android", at: 1 }, lastLogin: { platform: "Android", clientVersion: "1.0.0",
          clientBuild: 1, environment: "live", deviceModel: "Unknown", region: "KR", at: 1 } },
        economy: { wallet: { gold: 0, gem: -100, gemVersion: 3 }, resources: {}, heroes: {}, skills: {},
          stages: {}, activeStageRun: null, box: {}, runeSummary: {} },
        dailyLogin: { version: 0, nextDay: 1, lastClaimDayKey: "", serverDayKey: "2026-11-19",
          claimable: true, updatedAt: null, hasRecord: false } };
    }
    await route.fulfill({ status: 200, contentType: "application/json",
      headers: { "Access-Control-Allow-Origin": "*" }, body: JSON.stringify(body) });
  });
  await page.goto(`/live/users/${playerId}`);
  const section = page.locator("section").filter({ has: page.getByRole("heading", { name: "Google Play 구매 내역" }) });
  await expect(section.getByText("GPA.1111-1111-1111-11111")).toBeVisible();
  await expect(section.getByText("환불·취소")).toBeVisible();
  await expect(section.getByRole("button", { name: /환불/ })).toHaveCount(0);
  await page.screenshot({ path: testInfo.outputPath("purchase-history.png"), fullPage: true });
  await section.getByRole("button", { name: "다음" }).click();
  await expect(section.getByText("GPA.2222-2222-2222-22222")).toBeVisible();
  await section.getByRole("button", { name: "이전" }).click();
  await expect(section.getByText("GPA.1111-1111-1111-11111")).toBeVisible();
  await page.setViewportSize({ width: 390, height: 844 });
  const tableSizes = await section.locator(".table-wrap").evaluate((table) => ({
    available: table.clientWidth, content: table.scrollWidth,
  }));
  expect(tableSizes.content).toBeGreaterThan(tableSizes.available);
  expect(methods.every((method) => method === "GET")).toBe(true);
});
