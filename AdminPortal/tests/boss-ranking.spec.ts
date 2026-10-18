import { expect, test } from "@playwright/test";
import { mockBossSeasons } from "./helpers/boss-seasons";

const playerId = "c392e8b7-c03e-4374-a0db-c383230e0e5a";

test("admin can inspect, correct, and remove a season score", async ({ page }) => {
  await mockBossSeasons(page);
  await page.addInitScript(() => {
    sessionStorage.setItem("project-s-admin-session", JSON.stringify({
      accessToken: "test-access-token",
      idToken: "test-id-token",
      expiresAt: Math.floor(Date.now() / 1000) + 3600,
      sub: "admin-one", email: "admin@example.com", groups: ["admin"], role: "admin",
    }));
  });
  await page.route("**/runtime-config.json", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({
      apiBaseUrl: "http://localhost:3000", cognitoDomain: "https://login.example.com",
      clientId: "test-client", userPoolId: "ap-northeast-2_example",
      region: "ap-northeast-2", redirectUri: "http://localhost:5173/auth/callback",
      logoutUri: "http://localhost:5173/login", portalMode: "dev-only",
    }) });
  });
  let score = 1727;
  let version = 1;
  let status = "ACTIVE";
  const mutations: { method: string; body: Record<string, unknown> }[] = [];
  await page.route("http://localhost:3000/v1/boss-ranking**", async (route) => {
    const request = route.request();
    const entry = { playerId, displayName: "Boss Hunter", languageCode: "ko",
      profileIconId: "3", score, status, version, updatedAt: 1780000000 };
    let body: Record<string, unknown>;
    if (request.method() === "PUT" || request.method() === "DELETE") {
      const payload = request.postDataJSON() as Record<string, unknown>;
      mutations.push({ method: request.method(), body: payload });
      if (request.method() === "PUT") score = Number(payload.score);
      else { score = 0; status = "REMOVED"; }
      version++;
      body = { dataEnvironment: "dev", seasonId: "season-01",
        entry: { ...entry, score, status, version }, replayed: false };
    } else if (request.url().includes("/players/")) {
      body = { dataEnvironment: "dev", seasonId: "season-01", entry };
    } else {
      body = { dataEnvironment: "dev", seasonId: "season-01",
        items: status === "ACTIVE" ? [{ ...entry, rank: 1 }] : [], nextCursor: null };
    }
    await route.fulfill({ status: 200, contentType: "application/json",
      headers: { "Access-Control-Allow-Origin": "*" }, body: JSON.stringify(body) });
  });

  await page.goto("/dev/boss-ranking");
  await expect(page.getByRole("heading", { name: "보스 랭킹" })).toBeVisible();
  await expect(page.getByText("1,727").first()).toBeVisible();
  await page.getByRole("button", { name: "Boss Hunter" }).click();
  await page.getByLabel("변경할 점수").fill("1600");
  await page.getByLabel("변경 사유 (10자 이상)", { exact: true }).fill("비정상 점수 수동 검토 후 수정");
  await page.getByRole("button", { name: "점수 수정" }).click();
  await expect(page.getByText("점수를 저장했습니다. 새 순위가 반영됩니다.")).toBeVisible();
  expect(mutations[0].method).toBe("PUT");
  expect(mutations[0].body.score).toBe(1600);
  expect(mutations[0].body.expectedVersion).toBe(1);

  await page.getByLabel("변경 사유 (10자 이상)", { exact: true }).fill("비정상 기록 랭킹에서 제외 처리");
  page.once("dialog", (dialog) => dialog.accept());
  await page.getByRole("button", { name: "랭킹에서 제외" }).click();
  await expect(page.getByText("랭킹에서 제외했습니다. 이 시즌의 재등록도 차단됩니다.")).toBeVisible();
  expect(mutations[1].method).toBe("DELETE");
  expect(mutations[1].body.expectedVersion).toBe(2);
});
