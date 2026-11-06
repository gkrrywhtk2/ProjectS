import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useNavigate } from "react-router-dom";
import { z } from "zod";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { DataEnvironmentBadge } from "../components/DataEnvironmentBadge";
import { PlayerTable } from "../components/PlayerTable";

const PlayerIdSchema = z.string().uuid();

export function UsersPage() {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const navigate = useNavigate();
  const [lookup, setLookup] = useState("");
  const [withdrawalOnly, setWithdrawalOnly] = useState(false);
  const [cursor, setCursor] = useState<string | null>(null);
  const [history, setHistory] = useState<(string | null)[]>([]);
  useEffect(() => {
    setCursor(null);
    setHistory([]);
  }, [environment]);
  const query = useQuery({
    queryKey: ["environment", environment, "users", cursor, withdrawalOnly],
    queryFn: () => adminApi.users(config, environment, cursor, withdrawalOnly ? "withdrawal" : undefined),
  });
  const lookupValid = PlayerIdSchema.safeParse(lookup.trim()).success;
  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} PLAYER DIRECTORY</span><h1>유저 조회</h1>{query.data && <DataEnvironmentBadge environment={query.data.dataEnvironment} />}</div>{query.data && <span className="count-pill">{query.data.indexedPlayerCount.toLocaleString()} indexed</span>}</header>
    <section className="panel lookup-panel"><label htmlFor="player-id">Player ID 정확히 찾기</label><div className="inline-form"><input id="player-id" className="mono" value={lookup} onChange={(event) => setLookup(event.target.value)} placeholder="00000000-0000-0000-0000-000000000000" /><button className="button primary" type="button" disabled={!lookupValid} onClick={() => navigate(`/${environment}/users/${lookup.trim()}`)}>상세 열기</button></div><small>현재 선택한 데이터 서버에서 조회합니다. 닉네임 부분 검색은 지원하지 않습니다.</small></section>
    <section className="panel"><div className="section-header"><div><span className="eyebrow">RECENT</span><h2>{withdrawalOnly ? "삭제 예정 순" : "최근 접속 순"}</h2></div><label><input type="checkbox" checked={withdrawalOnly} onChange={(event) => { setWithdrawalOnly(event.target.checked); setCursor(null); setHistory([]); }} /> 탈퇴 유예·삭제 처리 중</label></div>
      {query.isLoading ? <LoadingState /> : query.error || !query.data ? <ErrorState error={query.error} retry={() => void query.refetch()} /> : <><PlayerTable players={query.data.items} environment={query.data.dataEnvironment} /><div className="pagination"><button className="button secondary" type="button" disabled={!history.length} onClick={() => { const previous = [...history]; setCursor(previous.pop() ?? null); setHistory(previous); }}>이전</button><button className="button secondary" type="button" disabled={!query.data.nextCursor} onClick={() => { setHistory((items) => [...items, cursor]); setCursor(query.data.nextCursor); }}>다음</button></div></>}
    </section>
  </div>;
}
