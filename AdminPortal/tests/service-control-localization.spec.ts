import { expect, test } from "@playwright/test";
import { resolve } from "node:path";
import { readFileSync } from "node:fs";

const contract: { languages: { state: string; nativeName: string }[] } = JSON.parse(readFileSync(
  resolve("../Infrastructure/boss-season-domain/python/project_s_languages.json"), "utf8"));

test("service messages follow released languages and retain optional fields across edits", async ({ page }) => {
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
  for (const language of contract.languages.filter(row => row.state === "released"))
    await expect(page.getByLabel(`${language.nativeName} 메시지`, { exact: true })).toBeVisible();
  await page.getByRole("button", { name: "정책 적용", exact: true }).click();
  await expect(page.getByText("정책 v2 적용 완료.")).toBeVisible();
  expect(writes[0].message).toEqual({ ko: "기존 안내", en: "Existing notice" });

  await page.getByLabel("日本語 메시지", { exact: true }).fill("メンテナンスのお知らせ");
  await page.getByRole("button", { name: "정책 적용", exact: true }).click();
  await expect(page.getByText("정책 v3 적용 완료.")).toBeVisible();
  expect(writes[1].message).toEqual({ ko: "기존 안내", en: "Existing notice", ja: "メンテナンスのお知らせ" });
  await page.reload();
  await expect(page.getByLabel("日本語 메시지", { exact: true })).toHaveValue("メンテナンスのお知らせ");
  await page.getByLabel("Português (Portugal) 메시지", { exact: true }).fill("Volta a ligar-te.");
  await page.getByLabel("Português (Brasil) 메시지", { exact: true }).fill("Conecte-se novamente.");
  await page.getByRole("button", { name: "정책 적용", exact: true }).click();
  await expect(page.getByText("정책 v4 적용 완료.")).toBeVisible();
  expect(writes[2].message).toEqual({ ko: "기존 안내", en: "Existing notice", ja: "メンテナンスのお知らせ",
    "pt-PT": "Volta a ligar-te.", "pt-BR": "Conecte-se novamente." });
  await page.reload();
  await expect(page.getByLabel("Português (Portugal) 메시지", { exact: true })).toHaveValue("Volta a ligar-te.");
  await expect(page.getByLabel("Português (Brasil) 메시지", { exact: true })).toHaveValue("Conecte-se novamente.");
  await page.screenshot({ path: resolve("../Logs/PortugueseLocalization/admin-service-control.png"), fullPage: true });
});
