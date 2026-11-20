import { z } from "zod";

export const DataEnvironmentSchema = z.enum(["dev", "live"]);

export const ServiceModeSchema = z.enum([
  "OPEN",
  "UPDATE_REQUIRED",
  "SOFT_MAINTENANCE",
  "HARD_MAINTENANCE",
  "READ_ONLY",
]);

export type ServiceMode = z.infer<typeof ServiceModeSchema>;

const BuildPolicySchema = z.object({
  minimumVersion: z.string(),
  minimumBuild: z.number().int().nonnegative(),
  storeUrl: z.string(),
});

export const ServiceControlSchema = z.object({
  version: z.number().int().positive(),
  mode: ServiceModeSchema,
  message: z.record(z.string()),
  retryAfterSeconds: z.number().int(),
  minimumClientBuilds: z.record(BuildPolicySchema),
  settlementGraceEndsAt: z.number().int().nullable(),
  updatedAt: z.number().int(),
  updatedBy: z.string().optional(),
  reason: z.string().optional(),
});

export const PermissionsSchema = z.object({
  role: z.enum(["viewer", "operator", "admin"]),
  canRead: z.boolean(),
  canChangeServiceControl: z.boolean(),
  allowedServiceControlModes: z.array(ServiceModeSchema),
});

const LinkedProvidersSchema = z.array(z.enum(["apple", "google"])).nullish();
export type LinkedProviders = z.infer<typeof LinkedProvidersSchema>;

export const PlayerListItemSchema = z.object({
  playerId: z.string().uuid(),
  displayName: z.string(),
  languageCode: z.string().min(1).nullish(),
  accountStatus: z.string(),
  withdrawalRequestedAt: z.number().int().optional(),
  deletionDueAt: z.number().int().optional(),
  linkedProviders: LinkedProvidersSchema,
  storageMode: z.string().nullish(),
  createdAt: z.number().int().nullish(),
  lastLoginAt: z.number().int().nullish(),
  lastLoginPlatform: z.string().nullish(),
  lastClientVersion: z.string().nullish(),
  lastClientBuild: z.number().int().nullish(),
  lastClientEnvironment: z.string().nullish(),
});

export const UserListSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  items: z.array(PlayerListItemSchema),
  nextCursor: z.string().nullable(),
  indexedPlayerCount: z.number().int().nonnegative(),
});

export const DashboardSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  serviceControl: ServiceControlSchema,
  indexedPlayerCount: z.number().int().nonnegative(),
  recentPlayers: z.array(PlayerListItemSchema),
});

export const ServiceControlResponseSchema = z.object({
  serviceControl: ServiceControlSchema,
  permissions: PermissionsSchema.optional(),
  replayed: z.boolean().optional(),
});

export const DailyLoginSchema = z.object({
  version: z.number().int().nonnegative(),
  nextDay: z.number().int().min(1).max(7),
  lastClaimDayKey: z.string(),
  serverDayKey: z.string(),
  claimable: z.boolean(),
  updatedAt: z.number().int().nullable(),
  hasRecord: z.boolean(),
});

export const DailyLoginAdjustmentResponseSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  dailyLogin: DailyLoginSchema,
  replayed: z.boolean(),
});

export const PlayerDataSectionSchema = z.enum([
  "profile", "progression", "wallet", "resources", "heroes", "skills", "stages", "box",
]);

export const EditablePlayerDataSectionSchema = z.object({
  version: z.number().int().nonnegative(),
  value: z.record(z.unknown()),
});

export const EditablePlayerDataSchema = z.record(PlayerDataSectionSchema, EditablePlayerDataSectionSchema);

export const PlayerDataAdjustmentResponseSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  playerId: z.string().uuid(),
  section: PlayerDataSectionSchema,
  version: z.number().int().nonnegative(),
  auditEventId: z.string(),
  changedAt: z.number().int(),
  replayed: z.boolean(),
});

export interface PlayerDataAdjustment {
  requestId: string;
  reason: string;
  expectedVersion: number;
  value: Record<string, unknown>;
}

export const BossRankingEntrySchema = z.object({
  rank: z.number().int().positive().optional(),
  playerId: z.string().uuid(),
  displayName: z.string(),
  languageCode: z.string(),
  profileIconId: z.string(),
  score: z.number().int().nonnegative(),
  status: z.enum(["ACTIVE", "REMOVED"]),
  version: z.number().int().nonnegative(),
  updatedAt: z.number().int(),
});

export const BossRankingPageSchema = z.object({
  phase: z.string().optional(),
  dataEnvironment: DataEnvironmentSchema,
  seasonId: z.string(),
  items: z.array(BossRankingEntrySchema),
  nextCursor: z.string().nullable(),
});

export const BossRankingEntryResponseSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  seasonId: z.string(),
  entry: BossRankingEntrySchema,
  replayed: z.boolean().optional(),
});

export const PlayerDetailSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  dailyLogin: DailyLoginSchema,
  editableData: EditablePlayerDataSchema.optional(),
  player: z.object({
    playerId: z.string().uuid(),
    displayName: z.string(),
    languageCode: z.string().min(1).nullish(),
    accountStatus: z.string(),
    withdrawalRequestedAt: z.number().int().optional(),
    deletionDueAt: z.number().int().optional(),
    withdrawalCancelledAt: z.number().int().optional(),
    linkedProviders: LinkedProvidersSchema,
    storageMode: z.string().nullish(),
    newPlayerBaselineVersion: z.number().int(),
    createdAt: z.number().int().nullable(),
    firstLogin: z.object({ platform: z.string(), at: z.number().int().nullable() }),
    lastLogin: z.object({
      platform: z.string(),
      clientVersion: z.string(),
      clientBuild: z.number().int(),
      environment: z.string().nullish(),
      deviceModel: z.string(),
      region: z.string(),
      at: z.number().int().nullable(),
    }),
  }),
  economy: z.object({
    wallet: z.record(z.unknown()),
    resources: z.record(z.unknown()),
    heroes: z.record(z.unknown()),
    skills: z.record(z.unknown()),
    stages: z.record(z.unknown()),
    activeStageRun: z.record(z.unknown()).nullable(),
    box: z.record(z.unknown()),
    runeSummary: z.record(z.unknown()),
  }),
});

export const RunePageSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  items: z.array(z.object({
    ownedRuneId: z.string(),
    runeDefinitionId: z.string(),
    location: z.string(),
    equippedHeroId: z.string().optional(),
    equippedSlotIndex: z.number().int().optional(),
  })),
  nextCursor: z.string().nullable(),
});

export const GooglePurchasePageSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  items: z.array(z.object({
    packageName: z.string().optional(),
    productId: z.string(), gems: z.number().int().positive(), testPurchase: z.boolean(),
    orderId: z.string().nullable(), status: z.enum(["GRANTED", "REVOKED"]),
    consumeStatus: z.enum(["PENDING", "CONSUMED", "CANCELLED"]),
    grantedAt: z.number().int().positive(), revokedAt: z.number().int().positive().nullable(),
  })),
  nextCursor: z.string().nullable(),
});

export const AuditPageSchema = z.object({
  items: z.array(z.object({
    eventId: z.string(),
    eventType: z.string(),
    actorSub: z.string(),
    actorUsername: z.string(),
    requestId: z.string(),
    target: z.record(z.unknown()),
    reason: z.string(),
    before: z.record(z.unknown()),
    after: z.record(z.unknown()),
    createdAt: z.number().int(),
  })),
  nextCursor: z.string().nullable(),
});

export const LocalizedMailTextSchema = z.record(z.string());
export const MailCatalogSchema = z.object({
  items: z.array(z.object({ itemId: z.string(), itemType: z.string(), displayName: z.string().min(1),
    names: LocalizedMailTextSchema, maxQuantity: z.number().int() })),
});
export type MailCatalogItem = z.infer<typeof MailCatalogSchema>["items"][number];
export const SentMailSchema = z.object({
  sourceType: z.string().optional(),
  seasonId: z.string().optional(),
  mailId: z.string(), scope: z.enum(["ALL", "PLAYER"]), playerId: z.string(),
  itemId: z.string(), quantity: z.number().int().positive(),
  title: LocalizedMailTextSchema, body: LocalizedMailTextSchema,
  titleCode: z.string().optional(), bodyCode: z.string().optional(),
  sentAt: z.number().int(), expiresAt: z.number().int(),
  claimedAt: z.number().int().nullable().optional(),
  cancelledAt: z.number().int().nullable().optional(),
});
export const SentMailPageSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  items: z.array(SentMailSchema), nextCursor: z.string().nullable(),
});
export const SendMailResponseSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  mail: SentMailSchema, replayed: z.boolean(),
});
export const CancelMailResponseSchema = z.object({
  dataEnvironment: DataEnvironmentSchema,
  mailId: z.string(), cancelledAt: z.number().int(), replayed: z.boolean(),
});

export type SentMail = z.infer<typeof SentMailSchema>;

export type ServiceControl = z.infer<typeof ServiceControlSchema>;
export type DailyLogin = z.infer<typeof DailyLoginSchema>;
export type Permissions = z.infer<typeof PermissionsSchema>;
export type PlayerListItem = z.infer<typeof PlayerListItemSchema>;
export type PlayerDetail = z.infer<typeof PlayerDetailSchema>;
export type PlayerDataSection = z.infer<typeof PlayerDataSectionSchema>;
export type EditablePlayerDataSection = z.infer<typeof EditablePlayerDataSectionSchema>;
export type BossRankingEntry = z.infer<typeof BossRankingEntrySchema>;
export type RunePage = z.infer<typeof RunePageSchema>;
export type AuditPage = z.infer<typeof AuditPageSchema>;
