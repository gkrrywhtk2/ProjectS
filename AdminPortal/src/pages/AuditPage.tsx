import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { JsonSummary } from "../components/JsonSummary";
import { Time } from "../components/Time";

export function AuditPage() {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const [actorInput, setActorInput] = useState("");
  const [actorSub, setActorSub] = useState("");
  const [cursor, setCursor] = useState<string | null>(null);
  const [history, setHistory] = useState<(string | null)[]>([]);
  useEffect(() => {
    setCursor(null);
    setHistory([]);
  }, [environment]);
  const query = useQuery({
    queryKey: ["environment", environment, "audit", actorSub, cursor],
    queryFn: () => adminApi.audit(config, environment, cursor, actorSub || undefined),
  });
  const applyFilter = () => {
    setActorSub(actorInput.trim());
    setCursor(null);
    setHistory([]);
  };
  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} IMMUTABLE OPERATIONS</span><h1>감사 로그</h1></div></header>
    <section className="panel lookup-panel"><label htmlFor="actor-sub">Actor sub 필터</label><div className="inline-form"><input id="actor-sub" className="mono" value={actorInput} onChange={(event) => setActorInput(event.target.value)} placeholder="비워두면 전체" /><button className="button secondary" type="button" onClick={applyFilter}>적용</button></div></section>
    {query.isLoading ? <LoadingState /> : query.error || !query.data ? <ErrorState error={query.error} retry={() => void query.refetch()} /> : <>
      <div className="audit-list">{query.data.items.length ? query.data.items.map((event) => <article className="panel audit-entry" key={event.eventId}><div className="audit-head"><div><span className="eyebrow">{event.eventType}</span><h2>{event.actorUsername}</h2><span className="mono subline">{event.actorSub}</span></div><Time value={event.createdAt} /></div><p className="audit-reason">{event.reason}</p><div className="audit-diff"><div><h3>Before</h3><JsonSummary value={event.before} /></div><div><h3>After</h3><JsonSummary value={event.after} /></div></div><small className="mono">request {event.requestId}</small></article>) : <div className="panel empty-state">감사 이벤트가 없습니다.</div>}</div>
      <div className="pagination"><button className="button secondary" disabled={!history.length} type="button" onClick={() => { const previous = [...history]; setCursor(previous.pop() ?? null); setHistory(previous); }}>이전</button><button className="button secondary" disabled={!query.data.nextCursor} type="button" onClick={() => { setHistory((items) => [...items, cursor]); setCursor(query.data.nextCursor); }}>다음</button></div>
    </>}
  </div>;
}
