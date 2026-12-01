import { createContext, useContext } from "react";
import { z } from "zod";

export const RuntimeConfigSchema = z.object({
  apiBaseUrl: z.string().url(),
  cognitoDomain: z.string().url(),
  clientId: z.string().min(1),
  userPoolId: z.string().min(1),
  region: z.string().min(1),
  redirectUri: z.string().url(),
  logoutUri: z.string().url(),
  portalMode: z.enum(["shared", "dev-only"]).optional(),
  liveReadOnly: z.boolean().optional(),
  liveTableCopy: z.boolean().optional(),
  liveServiceToggle: z.boolean().optional(),
  liveMail: z.boolean().optional(),
});

export type RuntimeConfig = z.infer<typeof RuntimeConfigSchema>;

const RuntimeConfigContext = createContext<RuntimeConfig | null>(null);

export async function loadRuntimeConfig(): Promise<RuntimeConfig> {
  const response = await fetch("/runtime-config.json", { cache: "no-store" });
  if (!response.ok) {
    throw new Error(`runtime-config.json 요청 실패 (${response.status})`);
  }
  return RuntimeConfigSchema.parse(await response.json());
}

export const RuntimeConfigProvider = RuntimeConfigContext.Provider;

export function useRuntimeConfig(): RuntimeConfig {
  const config = useContext(RuntimeConfigContext);
  if (!config) {
    throw new Error("Runtime config is not available.");
  }
  return config;
}
