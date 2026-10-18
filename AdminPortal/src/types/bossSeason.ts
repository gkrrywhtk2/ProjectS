import { z } from "zod";

const environment = z.enum(["dev", "live"]);
export const BossRewardTierSchema = z.object({
  tierOrder: z.number().int(), rankMin: z.number().int(), rankMax: z.number().int(), topPercent: z.number().int(),
  rewards: z.array(z.object({ itemId: z.string(), quantity: z.number().int().positive() })),
});
export const BossSeasonSchema = z.object({
  seasonId: z.string(), sequence: z.number().int(), displayName: z.string(), contentId: z.string(), bossId: z.string(),
  status: z.enum(["PLANNED", "ACTIVE", "CLOSED"]), startsAt: z.number().int(), endsAt: z.number().int(),
  timezone: z.literal("Asia/Seoul"), endMode: z.enum(["MONTH_END", "CUSTOM_TIME"]), version: z.number().int(),
  durationSeconds: z.number(), minimumClientBuild: z.number().int(), rewardTableVersion: z.string(),
  rewardTableHash: z.string(), rewardTiers: z.array(BossRewardTierSchema), nextSeasonId: z.string(),
});
export const BossJobSchema = z.object({
  seasonId: z.string(), phase: z.string(), version: z.number().int(), participantCount: z.number().optional(),
  eligibleCount: z.number().optional(), expectedMailCount: z.number().optional(), deliveredCount: z.number().optional(),
  deliveredMailCount: z.number().optional(), expectedTotals: z.record(z.number()).optional(),
  deliveredTotals: z.record(z.number()).optional(), lastProgressAt: z.number().optional(),
  error: z.string().nullish(), resumePhase: z.string().optional(),
});
export const BossCurrentSchema = z.object({
  dataEnvironment: environment, current: BossSeasonSchema, next: BossSeasonSchema.nullable(),
  serverNow: z.number().int(), automationEnabled: z.boolean(), version: z.number().int(), transitionStatus: z.string(),
});
export const BossSeasonDetailSchema = z.object({ dataEnvironment: environment, season: BossSeasonSchema, serverNow: z.number() });
export const BossSeasonListSchema = z.object({
  dataEnvironment: environment, items: z.array(BossSeasonSchema.extend({ settlement: BossJobSchema })),
  nextCursor: z.string().nullable(), serverNow: z.number(),
});
export const BossCatalogSchema = z.object({
  dataEnvironment: environment, items: z.array(z.object({ kind: z.enum(["CONTENT", "REWARD_TABLE"]),
    contentId: z.string().optional(), bossId: z.string().optional(), rewardTableVersion: z.string().optional() })),
  nextCursor: z.string().nullable(),
});
export const BossMutationSchema = z.object({ dataEnvironment: environment, value: z.record(z.unknown()), replayed: z.boolean(), serverNow: z.number() });
export const BossSettlementSchema = z.object({ dataEnvironment: environment, settlement: BossJobSchema, serverNow: z.number() });
export const BossAwardsSchema = z.object({ dataEnvironment: environment, phase: z.string(), nextCursor: z.string().nullable(),
  items: z.array(z.object({ rank: z.number(), playerId: z.string(), displayName: z.string(), score: z.number(),
    deliveryStatus: z.string(), tierOrder: z.number().nullable(), rewards: z.array(z.object({ itemId: z.string(), quantity: z.number() })),
    mails: z.array(z.object({ mailId: z.string(), status: z.string(), claimedAt: z.number().nullable() })) })),
});
export type BossSeason = z.infer<typeof BossSeasonSchema>;
export type BossJob = z.infer<typeof BossJobSchema>;
export type BossSeasonMutation = { requestId: string; expectedVersion: number; reason: string } & Record<string, unknown>;
