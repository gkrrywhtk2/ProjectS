export function JsonSummary({ value }: { value: unknown }) {
  return <pre className="json-summary">{JSON.stringify(value, null, 2)}</pre>;
}
