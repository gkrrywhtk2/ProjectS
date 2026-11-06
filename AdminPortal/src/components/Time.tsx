export function Time({ value, timeZone }: { value?: number | null; timeZone?: string }) {
  if (!value) return <span className="muted">—</span>;
  return <time dateTime={new Date(value * 1000).toISOString()}>{formatTime(value, timeZone)}</time>;
}

export function formatTime(value?: number | null, timeZone?: string): string {
  if (!value) return "—";
  return new Intl.DateTimeFormat("ko-KR", {
    timeZone,
    dateStyle: "medium",
    timeStyle: "short",
  }).format(new Date(value * 1000));
}
