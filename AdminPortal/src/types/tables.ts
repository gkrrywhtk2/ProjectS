import { z } from "zod";
import { DataEnvironmentSchema } from "./api";

export const TableSummarySchema = z.object({
  tableId: z.string(),
  title: z.string(),
  description: z.string(),
  kind: z.enum(["levels", "settings", "boxes"]),
  version: z.number().int().nonnegative(),
  hasPublished: z.boolean(),
  updatedAt: z.number().int().nullish(),
  updatedBy: z.string().nullish(),
});

export const TableListSchema = z.object({
  tables: z.array(TableSummarySchema),
  dataEnvironment: DataEnvironmentSchema.optional(),
});

const LevelsViewSchema = z.object({
  kind: z.literal("levels"),
  currency: z.string(),
  noun: z.string().optional(),
  caption: z.string().optional(),
  levels: z.array(z.number().int()),
  groups: z.array(z.object({ id: z.string(), label: z.string().nullish(), values: z.array(z.number().int()) })),
});

const SettingsViewSchema = z.object({
  kind: z.literal("settings"),
  items: z.array(z.object({
    key: z.string(),
    label: z.string(),
    unit: z.string(),
    value: z.number().int(),
    default: z.number().int(),
    min: z.number().int(),
    max: z.number().int(),
  })),
});

const BoxesViewSchema = z.object({
  kind: z.literal("boxes"),
  caption: z.string().optional(),
  boxes: z.array(z.object({
    stageId: z.string(),
    box: z.number().int(),
    items: z.array(z.object({ itemId: z.string(), count: z.number().int() })),
  })),
});

export const TableStateSchema = TableSummarySchema.extend({
  csv: z.string(),
  view: z.discriminatedUnion("kind", [LevelsViewSchema, SettingsViewSchema, BoxesViewSchema]),
  history: z.array(z.object({
    version: z.number().int().positive(),
    updatedAt: z.number().int().nullish(),
    updatedBy: z.string().nullish(),
    reason: z.string().nullish(),
    eventType: z.string().nullish(),
  })),
  dataEnvironment: DataEnvironmentSchema.optional(),
});

export const TablePreviewSchema = z.object({
  valid: z.boolean(),
  errors: z.array(z.string()),
  warnings: z.array(z.string()),
  diff: z.array(z.object({
    key: z.string(),
    label: z.string(),
    before: z.number().int(),
    after: z.number().int(),
  })),
  changeCount: z.number().int().nonnegative(),
  dataEnvironment: DataEnvironmentSchema.optional(),
});

export const TableCopyPreviewSchema = TablePreviewSchema.extend({
  sourceVersion: z.number().int().nonnegative(),
  sourceHasPublished: z.boolean(),
});

export const TableCommitSchema = z.object({
  version: z.number().int().positive(),
  changeCount: z.number().int().nonnegative(),
  replayed: z.boolean(),
  table: TableStateSchema,
  dataEnvironment: DataEnvironmentSchema.optional(),
});

export type TableSummary = z.infer<typeof TableSummarySchema>;
export type TableState = z.infer<typeof TableStateSchema>;
export type TablePreview = z.infer<typeof TablePreviewSchema>;
export type TableCopyPreview = z.infer<typeof TableCopyPreviewSchema>;
