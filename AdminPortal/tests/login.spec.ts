import { expect, test } from "@playwright/test";

test("unauthenticated visitor sees only the hosted-login action", async ({ page }) => {
  await page.goto("/login");
  await expect(page.getByRole("heading", { name: "ProjectS 관리자 포털" })).toBeVisible();
  await expect(page.getByRole("button", { name: "관리자 로그인" })).toBeVisible();
  await expect(page.getByText("회원가입")).toHaveCount(0);
});
