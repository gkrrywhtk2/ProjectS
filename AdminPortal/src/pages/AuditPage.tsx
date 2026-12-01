import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { JsonSummary } from "../components/JsonSummary";
import { Time } from "../components/Time";

const eventLabels: Record<string, string> = {
  PLAYER_DATA_ADJUSTED: "플레이어 데이터 보정",
  DAILY_LOGIN_ADJUSTED: "일일 출석 보정",
  SERVICE_CONTROL_UPDATED: "서비스 정책 변경",
  TABLE_PUBLISHED: "테이블 게시",
  TABLE_ROLLED_BACK: "테이블 되돌리기",
  TABLE_COPIED_FROM_DEV: "테이블 DEV 값 복사",
  MAIL_SENT: "우편 발송",
  MAIL_CANCELLED: "우편 취소",
  BOSS_RANKING_ENTRY_REMOVED: "보스 랭킹 기록 삭제",
  BOSS_RANKING_SCORE_EDITED: "보스 랭킹 점수 보정",
};

const sectionLabels: Record<string, string> = {
  profile: "Profile Data", progression: "Player Progression", wallet: "Wallet",
  resources: "Resource State", heroes: "Hero Summary", skills: "Skill Summary",
  stages: "Stage Summary", box: "Box State",
};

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
    <section className="panel lookup-panel"><label htmlFor="actor-sub">운영자 ID (Actor sub) 필터</label><div className="inline-form"><input id="actor-sub" className="mono" value={actorInput} onChange={(event) => setActorInput(event.target.value)} placeholder="비워두면 전체 운영자" /><button className="button secondary" type="button" onClick={applyFilter}>적용</button></div></section>
    {query.isLoading ? <LoadingState /> : query.error || !query.data ? <ErrorState error={query.error} retry={() => void query.refetch()} /> : <>
      <div className="audit-list">{query.data.items.length ? query.data.items.map((event) => <article className="panel audit-entry" key={event.eventId}><div className="audit-head"><div><span className="eyebrow">{eventLabels[event.eventType] ?? event.eventType}</span><h2>{event.actorUsername}</h2><span className="mono subline">{event.actorSub}</span></div><Time value={event.createdAt} /></div>
        {event.eventType === "PLAYER_DATA_ADJUSTED" && typeof event.target.id === "string" && <p>플레이어 <Link className="mono" to={`/${environment}/users/${encodeURIComponent(event.target.id)}`}>{event.target.id}</Link> · {typeof event.target.section === "string" ? sectionLabels[event.target.section] ?? event.target.section : "데이터"}</p>}
        <p className="audit-reason">{event.reason}</p><div className="audit-diff"><div><h3>Before</h3><JsonSummary value={event.before} /></div><div><h3>After</h3><JsonSummary value={event.after} /></div></div><small className="mono">{event.eventType} · request {event.requestId}</small></article>) : <div className="panel empty-state">감사 이벤트가 없습니다.</div>}</div>
      <div className="pagination"><button className="button secondary" disabled={!history.length} type="button" onClick={() => { const previous = [...history]; setCursor(previous.pop() ?? null); setHistory(previous); }}>이전</button><button className="button secondary" disabled={!query.data.nextCursor} type="button" onClick={() => { setHistory((items) => [...items, cursor]); setCursor(query.data.nextCursor); }}>다음</button></div>
    </>}
  </div>;
}
