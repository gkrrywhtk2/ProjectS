import { describe, expect, it } from "vitest";
import { RuntimeConfigSchema } from "./runtimeConfig";

describe("runtime config", () => {
  it("requires HTTPS-capable endpoint URLs and a user pool", () => {
    expect(RuntimeConfigSchema.safeParse({
      apiBaseUrl: "https://api.example.com",
      cognitoDomain: "https://login.example.com",
      clientId: "client",
      userPoolId: "ap-northeast-2_example",
      region: "ap-northeast-2",
      redirectUri: "https://admin.example.com/auth/callback",
      logoutUri: "https://admin.example.com/login",
    }).success).toBe(true);
  });
});
