import { expect, test } from "@playwright/test";
import { resolve } from "node:path";

test("service control preserves old notices until switching to the local default", async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem("project-s-admin-session", JSON.stringify({
    accessToken: "test-access-token", idToken: "test-id-token",
    expiresAt: Math.floor(Date.now() / 1000) + 3600,
    sub: "admin-one", email: "admin@example.com", groups: ["admin"], role: "admin",
  })));
  await page.route("**/runtime-config.json", route => route.fulfill({
    status: 200, contentType: "application/json", body: JSON.stringify({
      apiBaseUrl: "http://localhost:3000", cognitoDomain: "https://login.example.com",
      clientId: "test-client", userPoolId: "ap-northeast-2_example", region: "ap-northeast-2",
      redirectUri: "http://127.0.0.1:4173/auth/callback", logoutUri: "http://127.0.0.1:4173/login",
      portalMode: "shared",
    }),
  }));
  let control = {
    version: 1, mode: "OPEN", message: { ko: "기존 안내", en: "Existing notice" }, retryAfterSeconds: 60,
    minimumClientBuilds: Object.fromEntries(["iOS", "Android", "macOS"].map(platform =>
      [platform, { minimumVersion: "1.0.0", minimumBuild: 1, storeUrl: "" }])),
    settlementGraceEndsAt: null, updatedAt: 1,
  };
  const writes: Record<string, unknown>[] = [];
  await page.route("http://localhost:3000/v1/environments/dev/service-control", async route => {
    const request = route.request();
    const headers = { "Access-Control-Allow-Origin": "*", "Access-Control-Allow-Methods": "GET, PUT, OPTIONS",
      "Access-Control-Allow-Headers": "Authorization, Content-Type" };
    if (request.method() === "OPTIONS") {
      await route.fulfill({ status: 204, headers });
      return;
    }
    if (request.method() === "PUT") {
      const payload = request.postDataJSON();
      writes.push(payload);
      control = { ...control, ...payload, version: control.version + 1 };
    }
    await route.fulfill({ status: 200, contentType: "application/json", headers,
      body: JSON.stringify({ serviceControl: control, permissions: { role: "admin", canRead: true,
        canChangeServiceControl: true, allowedServiceControlModes: ["OPEN"] } }) });
  });
  await page.goto("/dev/service-control");
  const source = page.getByLabel("점검 및 업데이트 안내");
  await expect(source).toHaveValue("legacy");
  await expect(page.getByText("기존 사용자 지정 안내 유지", { exact: true })).toHaveCount(1);
  await page.getByLabel("플랫폼 추가", { exact: true }).fill("Windows");
  await page.getByRole("button", { name: "플랫폼 추가", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Windows", exact: true })).toBeVisible();
  await page.getByRole("button", { name: "정책 적용", exact: true }).click();
  await expect(page.getByText("정책 v2 적용 완료.")).toBeVisible();
  expect(writes[0].message).toEqual({ ko: "기존 안내", en: "Existing notice" });
  expect(writes[0].minimumClientBuilds).toMatchObject({ Windows: { minimumVersion: "0", minimumBuild: 0, storeUrl: "" } });

  await source.selectOption("local");
  await page.getByRole("button", { name: "정책 적용", exact: true }).click();
  await expect(page.getByText("정책 v3 적용 완료.")).toBeVisible();
  expect(writes[1].message).toEqual({ ko: "", en: "" });
  expect(writes[1].minimumClientBuilds).toMatchObject({ Windows: { minimumVersion: "0", minimumBuild: 0, storeUrl: "" } });
  await page.reload();
  await expect(source).toHaveValue("local");
  await page.screenshot({ path: resolve("../Logs/ServerValidationFix-2026-11-14/admin-service-code.png"), fullPage: true });
});
