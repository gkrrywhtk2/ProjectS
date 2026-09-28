import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useNavigate } from "react-router-dom";
import { z } from "zod";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { PlayerTable } from "../components/PlayerTable";

const PlayerIdSchema = z.string().uuid();

export function UsersPage() {
  const config = useRuntimeConfig();
  const navigate = useNavigate();
  const [lookup, setLookup] = useState("");
  const [cursor, setCursor] = useState<string | null>(null);
  const [history, setHistory] = useState<(string | null)[]>([]);
  const query = useQuery({
    queryKey: ["users", cursor],
    queryFn: () => adminApi.users(config, cursor),
  });
  const lookupValid = PlayerIdSchema.safeParse(lookup.trim()).success;
  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">PLAYER DIRECTORY</span><h1>유저 조회</h1></div>{query.data && <span className="count-pill">{query.data.indexedPlayerCount.toLocaleString()} indexed</span>}</header>
    <section className="panel lookup-panel"><label htmlFor="player-id">Player ID 정확히 찾기</label><div className="inline-form"><input id="player-id" className="mono" value={lookup} onChange={(event) => setLookup(event.target.value)} placeholder="00000000-0000-0000-0000-000000000000" /><button className="button primary" type="button" disabled={!lookupValid} onClick={() => navigate(`/users/${lookup.trim()}`)}>상세 열기</button></div><small>닉네임 부분 검색은 지원하지 않습니다.</small></section>
    <section className="panel"><div className="section-header"><div><span className="eyebrow">RECENT</span><h2>최근 접속 순</h2></div></div>
      {query.isLoading ? <LoadingState /> : query.error || !query.data ? <ErrorState error={query.error} retry={() => void query.refetch()} /> : <><PlayerTable players={query.data.items} /><div className="pagination"><button className="button secondary" type="button" disabled={!history.length} onClick={() => { const previous = [...history]; setCursor(previous.pop() ?? null); setHistory(previous); }}>이전</button><button className="button secondary" type="button" disabled={!query.data.nextCursor} onClick={() => { setHistory((items) => [...items, cursor]); setCursor(query.data.nextCursor); }}>다음</button></div></>}
    </section>
  </div>;
}
