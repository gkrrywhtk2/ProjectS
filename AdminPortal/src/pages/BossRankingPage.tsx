import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { z } from "zod";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { adminApi } from "../api/queries";
import { useAuth } from "../auth/AuthContext";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { DataEnvironmentBadge } from "../components/DataEnvironmentBadge";

import { BossSeasonPanel, useServerTime } from "../components/BossSeasonPanel";
import type { BossSeason } from "../types/bossSeason";
const maxScore = 999_999_999_999;

function flag(language: string): string {
  if (language === "ko") return "🇰🇷";
  if (language === "ja") return "🇯🇵";
  return "🇬🇧";
}

export function BossRankingPage() {
  const { environment } = useAdminEnvironment();
  return <BossRankingContent key={environment} />;
}

function BossRankingContent() {
  const config = useRuntimeConfig();
  const { environment, readOnly } = useAdminEnvironment();
  const auth = useAuth();
  const queryClient = useQueryClient();
  const [seasonInfo, setSeasonInfo] = useState<{ season: BossSeason; serverNow: number } | null>(null);
  const seasonId = seasonInfo?.season.seasonId;
  const serverNow = useServerTime(seasonInfo?.serverNow);
  const [cursor, setCursor] = useState<string | null>(null);
  const [history, setHistory] = useState<(string | null)[]>([]);
  const [lookup, setLookup] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [score, setScore] = useState("");
  const [reason, setReason] = useState("");
  const [notice, setNotice] = useState("");
  useEffect(() => {
    setCursor(null); setHistory([]); setSelectedId(null); setLookup("");
    setScore(""); setReason(""); setNotice("");
  }, [environment, seasonId]);

  const ranking = useQuery({
    queryKey: ["environment", environment, "boss-ranking", seasonId, cursor],
    queryFn: () => adminApi.bossRanking(config, environment, seasonId!, cursor),
    refetchInterval: (query) => query.state.data?.phase && query.state.data.phase !== "COMPLETED" ? 15000 : false,
    enabled: !!seasonId,
  });
  const detail = useQuery({
    queryKey: ["environment", environment, "boss-ranking-entry", seasonId, selectedId],
    queryFn: () => adminApi.bossRankingEntry(config, environment, seasonId!, selectedId!),
    enabled: selectedId !== null && !!seasonId,
  });
  useEffect(() => {
    if (detail.data?.entry) setScore(String(detail.data.entry.score));
  }, [detail.data]);

  const mutation = useMutation({
    mutationFn: ({ remove, playerId, expectedVersion, nextScore, explanation, requestId }: {
      remove: boolean; playerId: string; expectedVersion: number;
      nextScore?: number; explanation: string; requestId: string;
    }) => adminApi.changeBossRankingEntry(config, environment, seasonId!, playerId,
      {
        requestId, expectedVersion,
        reason: explanation, ...(remove ? {} : { score: nextScore }),
      }, remove),
    onSuccess: (result) => {
      queryClient.setQueryData(
        ["environment", environment, "boss-ranking-entry", seasonId, result.entry.playerId], result);
      setNotice(result.entry.status === "REMOVED"
        ? "랭킹에서 제외했습니다. 이 시즌의 재등록도 차단됩니다."
        : "점수를 저장했습니다. 새 순위가 반영됩니다.");
      setReason("");
      void queryClient.invalidateQueries({ queryKey: ["environment", environment, "boss-ranking"] });
    },
  });

  const entry = detail.data?.entry;
  const canEdit = !readOnly && auth.session?.role === "admin" && seasonInfo?.season.status === "ACTIVE" && seasonInfo.season.endsAt > serverNow;
  const validLookup = z.string().uuid().safeParse(lookup.trim()).success;
  const parsedScore = Number(score);
  const validScore = Number.isSafeInteger(parsedScore) && parsedScore >= 1 && parsedScore <= maxScore;
  const validReason = reason.trim().length <= 500;
  const pending = mutation.isPending;

  return <div className="page">
    <header className="page-header">
      <div><span className="eyebrow">{seasonInfo ? `${seasonInfo.season.displayName} · ${seasonInfo.season.bossId}` : "BOSS RANKING"}</span><h1>보스 랭킹</h1>
        {ranking.data && <DataEnvironmentBadge environment={ranking.data.dataEnvironment} />}</div>
      <span className="count-pill">최고 피해 순</span>
    </header>
    <BossSeasonPanel onSeason={setSeasonInfo} />
    {seasonId && <><section className="panel">
      <div className="section-header"><div><span className="eyebrow">{seasonInfo?.season.displayName}</span><h2>{seasonInfo?.season.status === "CLOSED" ? "최종 순위" : "현재 순위"}</h2></div></div>
      {ranking.isLoading ? <LoadingState /> : ranking.error || !ranking.data ?
        <ErrorState error={ranking.error} retry={() => void ranking.refetch()} /> :
        <><div className="table-wrap"><table><thead><tr>
          <th>순위</th><th>언어</th><th>닉네임</th><th>프로필 아이콘</th><th>최고 피해</th><th>갱신</th>
        </tr></thead><tbody>{ranking.data.items.map((row) => <tr key={row.playerId}>
          <td className="mono">{row.rank}</td>
          <td title={row.languageCode} className="ranking-flag">{flag(row.languageCode)}</td>
          <td><button className="text-button" type="button" onClick={() => {
            setSelectedId(row.playerId); setLookup(row.playerId); setNotice("");
          }}>{row.displayName}</button><small className="ranking-player-id mono">{row.playerId}</small></td>
          <td className="mono">{row.profileIconId}</td>
          <td className="ranking-score">{row.score.toLocaleString()}</td>
          <td>{row.updatedAt ? new Date(row.updatedAt * 1000).toLocaleString() : "—"}</td>
        </tr>)}</tbody></table></div>
        {ranking.data.items.length === 0 && <div className="empty-state">{ranking.data.phase && ranking.data.phase !== "COMPLETED"
          ? "최종 순위를 확정하고 있습니다. 위 정산 진행 상태를 확인해 주세요." : "이 시즌의 등록된 점수가 없습니다."}</div>}
        <div className="pagination">
          <button className="button secondary" type="button" disabled={!history.length} onClick={() => {
            const previous = [...history]; setCursor(previous.pop() ?? null); setHistory(previous);
          }}>이전</button>
          <button className="button secondary" type="button" disabled={!ranking.data.nextCursor} onClick={() => {
            setHistory((items) => [...items, cursor]); setCursor(ranking.data!.nextCursor);
          }}>다음</button>
        </div></>}
    </section>

    <section className="panel lookup-panel">
      <div className="section-header"><div><span className="eyebrow">MODERATION</span><h2>점수 조회·관리</h2></div></div>
      <label htmlFor="boss-player-id">Player ID로 찾기</label>
      <div className="inline-form"><input id="boss-player-id" className="mono" value={lookup}
        onChange={(event) => setLookup(event.target.value)}
        placeholder="00000000-0000-0000-0000-000000000000" />
        <button className="button secondary" type="button" disabled={!validLookup}
          onClick={() => { setSelectedId(lookup.trim()); setNotice(""); }}>조회</button></div>
      <small>순위에 보이지 않는 제외 기록도 Player ID로 조회할 수 있습니다.</small>
      {detail.isLoading && <LoadingState />}
      {detail.error && <ErrorState error={detail.error} retry={() => void detail.refetch()} />}
      {entry && <div className="ranking-editor">
        <div className="current-strip">
          <div><span>유저</span><strong>{flag(entry.languageCode)} {entry.displayName}</strong>
            <small><Link to={`/${environment}/users/${entry.playerId}`}>유저 상세</Link></small></div>
          <div><span>상태</span><strong>{entry.status === "ACTIVE" ? "등록 중" : "랭킹 제외"}</strong></div>
          <div><span>현재 점수 · 버전</span><strong>{entry.score.toLocaleString()} · v{entry.version}</strong></div>
        </div>
        {canEdit ? <>
          <div className="form-grid compact">
            <div className="field"><label htmlFor="boss-score">변경할 점수</label><input id="boss-score" type="number"
              min="1" max={maxScore} step="1" value={score} onChange={(event) => setScore(event.target.value)} /></div>
            <div className="field"><label htmlFor="boss-reason">변경 사유 (선택)</label><input id="boss-reason"
              value={reason} onChange={(event) => setReason(event.target.value)}
              placeholder="예: 비정상 점수 확인 후 조정" maxLength={500} /></div>
          </div>
          <div className="ranking-actions">
            <button className="button primary" type="button"
              disabled={pending || !validScore || !validReason || (entry.status === "ACTIVE" && parsedScore === entry.score)}
              onClick={() => { setNotice(""); mutation.mutate({ requestId: crypto.randomUUID(), remove: false, playerId: entry.playerId,
                expectedVersion: entry.version, nextScore: parsedScore, explanation: reason.trim() }); }}>
              {entry.status === "REMOVED" ? "점수 저장·복구" : "점수 수정"}</button>
            <button className="button danger" type="button"
              disabled={pending || !validReason || entry.status === "REMOVED"}
              onClick={() => {
                if (window.confirm("이 유저를 이번 시즌 랭킹에서 제외하고 재등록을 차단할까요?")) {
                  setNotice(""); mutation.mutate({ requestId: crypto.randomUUID(), remove: true, playerId: entry.playerId,
                    expectedVersion: entry.version, explanation: reason.trim() });
                }
              }}>랭킹에서 제외</button>
          </div>
          <p className="muted">랭킹 기록만 제외합니다. 계정과 다른 게임 데이터는 유지됩니다. 점수를 다시 저장하면 복구할 수 있습니다.</p>
        </> : <p className="muted">점수 변경과 제외는 진행 중인 시즌에서 admin 권한으로 가능합니다.</p>}
      </div>}
      {mutation.error && <p className="error-text" role="alert">{mutation.error.message}</p>}
      {notice && <p className="notice success" role="status">{notice}</p>}
    </section></>}
  </div>;
}
