import { describe, expect, it } from "vitest";
import { ServiceControlSchema, UserListSchema } from "./api";

describe("admin API schemas", () => {
  it("rejects a service control response with an unknown mode", () => {
    const result = ServiceControlSchema.safeParse({
      version: 1,
      mode: "SHUTDOWN",
      message: { ko: "", en: "" },
      retryAfterSeconds: 300,
      minimumClientBuilds: {},
      settlementGraceEndsAt: null,
      updatedAt: 0,
    });
    expect(result.success).toBe(false);
  });

  it("does not accept raw DynamoDB keys in user list items", () => {
    const result = UserListSchema.parse({
      dataEnvironment: "dev",
      items: [{
        playerId: "c392e8b7-c03e-4374-a0db-c383230e0e5a",
        displayName: "Player",
        accountStatus: "ACTIVE",
        pk: "player#secret",
      }],
      nextCursor: null,
      indexedPlayerCount: 1,
    });
    expect(result.items[0]).not.toHaveProperty("pk");
  });
});
