import type { ServiceMode } from "../types/api";

export function StatusBadge({ mode }: { mode: ServiceMode }) {
  return <span className={`status-badge status-${mode.toLowerCase()}`}>{mode}</span>;
}
