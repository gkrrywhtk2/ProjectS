import { expect, test, type Page } from "@playwright/test";
import { mockBossSeasons } from "./helpers/boss-seasons";

async function setup(page: Page, role = "admin") {
  await page.addInitScript((userRole) => sessionStorage.setItem("project-s-admin-session", JSON.stringify({
    accessToken: "test-access-token", idToken: "test-id-token", expiresAt: Math.floor(Date.now() / 1000) + 3600,
    sub: "admin-one", email: "admin@example.com", groups: [userRole], role: userRole,
  })), role);
  await page.route("**/runtime-config.json", (route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({
    apiBaseUrl: "http://localhost:3000", cognitoDomain: "https://login.example.com", clientId: "test-client",
    userPoolId: "ap-northeast-2_example", region: "ap-northeast-2", redirectUri: "http://localhost:5173/auth/callback",
    logoutUri: "http://localhost:5173/login", portalMode: "dev-only",
  }) }));
  await page.route("http://localhost:3000/v1/boss-ranking**", (route) => route.fulfill({ status: 200, contentType: "application/json",
    body: JSON.stringify({ dataEnvironment: "dev", seasonId: "season-01", items: [], nextCursor: null }) }));
}

test("deadline editing uses KST and preserves the request ID on a failed network retry", async ({ page }) => {
  await setup(page);
  const fixture = await mockBossSeasons(page, { failFirstSave: true });
  await page.goto("/dev/boss-ranking");
  await expect(page.getByRole("heading", { name: "시즌 일정·정산" })).toBeVisible();
  const end = fixture.now + 1200;
  await page.getByLabel("종료 날짜·시각 (KST)").fill(new Date((end + 9 * 3600) * 1000).toISOString().slice(0, 19));
  await page.getByLabel("일정 변경 사유 (10자 이상)").fill("운영 일정 검토 후 종료 시각 변경");
  page.on("dialog", (dialog) => dialog.accept());
  await page.getByRole("button", { name: "종료일 저장" }).click();
  await expect(page.getByRole("alert")).toBeVisible();
  await page.getByRole("button", { name: "종료일 저장" }).click();
  await expect(page.getByText("시즌 운영 설정을 저장했습니다.", { exact: true })).toBeVisible();
  expect(fixture.requests).toHaveLength(2);
  expect(fixture.requests[0].body.requestId).toBe(fixture.requests[1].body.requestId);
  expect(fixture.requests[1].body.endsAt).toBe(end);
  expect(fixture.requests[1].body.expectedVersion).toBe(1);
  await page.screenshot({ path: test.info().outputPath("boss-season-admin.png"), fullPage: true });
});

test("viewer sees the season deadline and rewards without mutation controls", async ({ page }) => {
  await setup(page, "viewer");
  await mockBossSeasons(page);
  await page.goto("/dev/boss-ranking");
  await expect(page.getByText("서버 기준 남은 시간")).toBeVisible();
  await expect(page.getByRole("button", { name: "종료일 저장" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "자동화 중지" })).toHaveCount(0);
  await page.getByText("시즌 보상표 · boss-rank-v1").click();
  await expect(page.getByRole("cell", { name: "에픽 열쇠 5 · 보석 1,000" })).toBeVisible();
});

test("closed season has immutable ranking and resumes only its failed settlement", async ({ page }) => {
  await setup(page);
  const fixture = await mockBossSeasons(page, { closed: true });
  await page.goto("/dev/boss-ranking");
  await expect(page.getByRole("heading", { name: "처리 실패" })).toBeVisible();
  await expect(page.getByRole("button", { name: "종료일 저장" })).toHaveCount(0);
  await page.getByLabel("자동화 변경·정산 재개 사유 (10자 이상)").fill("계정 데이터 복구 후 정산 재개");
  await page.getByRole("button", { name: "실패 지점부터 재개" }).click();
  await expect(page.getByRole("heading", { name: "보상 우편 발행" })).toBeVisible();
  expect(fixture.requests[0].path).toBe("/season-01/settlement/retry");
  expect(fixture.requests[0].body.expectedVersion).toBe(7);
});
