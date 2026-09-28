export function Time({ value }: { value?: number | null }) {
  if (!value) return <span className="muted">—</span>;
  return <time dateTime={new Date(value * 1000).toISOString()}>{formatTime(value)}</time>;
}

export function formatTime(value?: number | null): string {
  if (!value) return "—";
  return new Intl.DateTimeFormat("ko-KR", {
    dateStyle: "medium",
    timeStyle: "short",
  }).format(new Date(value * 1000));
}
