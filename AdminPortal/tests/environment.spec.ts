import { expect, test } from "@playwright/test";

const playerId = "c392e8b7-c03e-4374-a0db-c383230e0e5a";

test("live user data remains labeled live after a page reload", async ({ page }) => {
  await page.addInitScript(() => {
    sessionStorage.setItem("project-s-admin-session", JSON.stringify({
      accessToken: "test-access-token",
      idToken: "test-id-token",
      expiresAt: Math.floor(Date.now() / 1000) + 3600,
      sub: "viewer-one",
      email: "viewer@example.com",
      groups: ["viewer"],
      role: "viewer",
    }));
  });
  await page.route("http://localhost:3000/v1/environments/**", async (route) => {
    if (route.request().method() === "OPTIONS") {
      await route.fulfill({
        status: 204,
        headers: {
          "Access-Control-Allow-Origin": "*",
          "Access-Control-Allow-Methods": "GET, OPTIONS",
          "Access-Control-Allow-Headers": "Authorization, Content-Type",
        },
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Access-Control-Allow-Origin": "*" },
      body: JSON.stringify({
        dataEnvironment: "live",
        items: [{ playerId, displayName: "Live player", accountStatus: "ACTIVE", lastClientEnvironment: "dev" }],
        nextCursor: null,
        indexedPlayerCount: 1,
      }),
    });
  });

  await page.goto("/live/users");
  await expect(page.getByRole("link", { name: "Live player" })).toHaveAttribute("href", `/live/users/${playerId}`);
  await expect(page.getByText("데이터 서버: 라이브 서버 (LIVE)").first()).toBeVisible();

  await page.reload();
  await expect(page.getByRole("link", { name: "Live player" })).toHaveAttribute("href", `/live/users/${playerId}`);
  await expect(page.getByText("데이터 서버: 라이브 서버 (LIVE)").first()).toBeVisible();
});

test("existing dev-only user link shows its data server", async ({ page }) => {
  await page.addInitScript(() => {
    sessionStorage.setItem("project-s-admin-session", JSON.stringify({
      accessToken: "test-access-token",
      idToken: "test-id-token",
      expiresAt: Math.floor(Date.now() / 1000) + 3600,
      sub: "viewer-one",
      email: "viewer@example.com",
      groups: ["viewer"],
      role: "viewer",
    }));
  });
  await page.route("**/runtime-config.json", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        apiBaseUrl: "http://localhost:3000",
        cognitoDomain: "https://login.example.com",
        clientId: "test-client",
        userPoolId: "ap-northeast-2_example",
        region: "ap-northeast-2",
        redirectUri: "http://localhost:5173/auth/callback",
        logoutUri: "http://localhost:5173/login",
        portalMode: "dev-only",
      }),
    });
  });
  await page.route("http://localhost:3000/v1/users/**", async (route) => {
    if (route.request().method() === "OPTIONS") {
      await route.fulfill({
        status: 204,
        headers: {
          "Access-Control-Allow-Origin": "*",
          "Access-Control-Allow-Methods": "GET, OPTIONS",
          "Access-Control-Allow-Headers": "Authorization, Content-Type",
        },
      });
      return;
    }
    const body = route.request().url().includes("/runes?") ?
      { items: [], nextCursor: null } :
      {
        dailyLogin: {
          version: 0, nextDay: 1, lastClaimDayKey: "",
          serverDayKey: "2026-10-16", claimable: true,
          updatedAt: null, hasRecord: false,
        },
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
            deviceModel: "Unknown", region: "Unknown", at: 1,
          },
        },
        economy: {
          wallet: {}, resources: {}, heroes: {}, skills: {}, stages: {},
          activeStageRun: null, box: {}, runeSummary: {},
        },
      };
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Access-Control-Allow-Origin": "*" },
      body: JSON.stringify(body),
    });
  });

  await page.goto(`/users/${playerId}`);
  await expect(page).toHaveURL(new RegExp(`/dev/users/${playerId}$`));
  await expect(page.getByRole("heading", { name: "Dev player" })).toBeVisible();
  await expect(page.getByText("데이터 서버: 개발 서버 (DEV)").first()).toBeVisible();
  await expect(page.getByText("준비 중")).toBeVisible();
});
