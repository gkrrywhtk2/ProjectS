import type { Page } from "@playwright/test";

export async function mockBossSeasons(page: Page, options: { failFirstSave?: boolean; closed?: boolean } = {}) {
  const now = Math.floor(Date.now() / 1000);
  const season = { seasonId: "season-01", sequence: 1, displayName: "SEASON 01", contentId: "season-01", bossId: "Boss04",
    status: options.closed ? "CLOSED" : "ACTIVE", startsAt: now - 86400, endsAt: options.closed ? now - 10 : now + 3600,
    timezone: "Asia/Seoul", endMode: "CUSTOM_TIME", version: 1, durationSeconds: 300, minimumClientBuild: 10,
    rewardTableVersion: "boss-rank-v1", rewardTableHash: "test-hash", nextSeasonId: "season-02",
    rewardTiers: [{ tierOrder: 1, rankMin: 1, rankMax: 1, topPercent: 0,
      rewards: [{ itemId: "epic_key", quantity: 5 }, { itemId: "gem", quantity: 1000 }] }] };
  const next = { ...season, seasonId: "season-02", sequence: 2, displayName: "SEASON 02", status: "PLANNED",
    startsAt: season.endsAt, endsAt: season.endsAt + 30 * 86400, nextSeasonId: "season-03" };
  const job = { seasonId: season.seasonId, phase: options.closed ? "FAILED" : "NOT_CLOSED", version: options.closed ? 7 : 0,
    participantCount: 102, eligibleCount: 100, deliveredCount: 98, deliveredMailCount: 101, expectedMailCount: 103,
    lastProgressAt: now - 300, error: options.closed ? "PLAYER_NOT_FOUND" : null };
  const requests: { path: string; body: Record<string, unknown> }[] = [];
  let firstSave = true;
  let automationEnabled = true;
  await page.route(/http:\/\/localhost:3000\/v1\/(?:environments\/(?:dev|live)\/)?boss-seasons(?:[/?].*)?$/, async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.split("boss-seasons")[1];
    const dataEnvironment = url.pathname.includes("/live/") ? "live" : "dev";
    let body: Record<string, unknown>;
    if (request.method() === "PATCH" || request.method() === "POST") {
      const payload = request.postDataJSON() as Record<string, unknown>;
      requests.push({ path, body: payload });
      if (options.failFirstSave && firstSave) {
        firstSave = false;
        await route.abort("failed");
        return;
      }
      if (path.endsWith("/schedule")) { season.endsAt = Number(payload.endsAt); season.version++; next.startsAt = season.endsAt; }
      if (path.endsWith("/retry")) { job.phase = "DELIVERING"; job.error = null; }
      if (path === "/automation") automationEnabled = Boolean(payload.enabled);
      body = { dataEnvironment, value: season, serverNow: now, replayed: false };
    } else if (path === "/current") {
      body = { dataEnvironment, current: season, next, serverNow: now, automationEnabled, version: 1, transitionStatus: "READY" };
    } else if (path === "") {
      body = { dataEnvironment, items: [{ ...season, settlement: job }, { ...next, settlement: { ...job, seasonId: next.seasonId, phase: "NOT_CLOSED" } }], nextCursor: null, serverNow: now };
    } else if (path === "/catalog") {
      body = { dataEnvironment, items: [{ kind: "CONTENT", contentId: "season-01", bossId: "Boss04" },
        { kind: "REWARD_TABLE", rewardTableVersion: "boss-rank-v1" }], nextCursor: null };
    } else if (path.endsWith("/settlement")) {
      body = { dataEnvironment, settlement: job, serverNow: now };
    } else if (path.endsWith("/awards")) {
      body = { dataEnvironment, phase: job.phase, items: [], nextCursor: null };
    } else {
      body = { dataEnvironment, season: path.includes("season-02") ? next : season, serverNow: now };
    }
    await route.fulfill({ status: 200, contentType: "application/json", headers: { "Access-Control-Allow-Origin": "*" }, body: JSON.stringify(body) });
  });
  return { now, season, next, requests };
}
