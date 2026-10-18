import { useEffect, useRef, useState } from "react";
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { adminApi } from "../api/queries";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import type { BossSeason, BossSeasonMutation } from "../types/bossSeason";
import { ErrorState, LoadingState } from "./AsyncState";

export function formatKst(timestamp: number): string {
  return new Intl.DateTimeFormat("ko-KR", { timeZone: "Asia/Seoul", year: "numeric", month: "2-digit",
    day: "2-digit", hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" }).format(timestamp * 1000) + " KST";
}
export function nextMonthEnd(timestamp: number): number {
  const local = new Date((timestamp + 9 * 3600) * 1000);
  return Date.UTC(local.getUTCFullYear(), local.getUTCMonth() + 1, 1) / 1000 - 9 * 3600;
}
export function useServerTime(serverNow?: number): number {
  const [now, setNow] = useState(serverNow ?? 0);
  useEffect(() => {
    if (serverNow === undefined) return;
    const anchor = performance.now();
    setNow(serverNow);
    const timer = window.setInterval(() => setNow(serverNow + (performance.now() - anchor) / 1000), 1000);
    return () => window.clearInterval(timer);
  }, [serverNow]);
  return now;
}

type Operation = "schedule" | "configuration" | "retry" | "automation";
type Change = { seasonId: string | null; action: Operation; body: Omit<BossSeasonMutation, "requestId"> };
const phaseLabel: Record<string, string> = { NOT_CLOSED: "정산 시작 전", SNAPSHOTTING: "최종 순위 확정",
  PLANNING: "보상 계획 작성", DELIVERING: "보상 우편 발행", VERIFYING: "지급 결과 검증", COMPLETED: "발행 완료", FAILED: "처리 실패" };
const mailLabel: Record<string, string> = { UNCLAIMED: "수령 대기", CLAIMED: "수령 완료", EXPIRED: "만료", HISTORY_EXPIRED: "수령 이력 보존 기간 경과" };

export function BossSeasonPanel({ onSeason }: { onSeason: (value: { season: BossSeason; serverNow: number } | null) => void }) {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const canWrite = useAuth().session?.role === "admin";
  const cache = useQueryClient();
  const [selected, setSelected] = useState<string | null>(null);
  const [notice, setNotice] = useState("");
  const [reason, setReason] = useState("");
  const [awardCursor, setAwardCursor] = useState<string | null>(null);
  const key = ["environment", environment, "boss-seasons"];
  const current = useQuery({ queryKey: [...key, "current"], queryFn: () => adminApi.bossSeasonsCurrent(config, environment), refetchInterval: 15000 });
  const list = useInfiniteQuery({ queryKey: [...key, "list"], initialPageParam: null as string | null,
    queryFn: ({ pageParam }) => adminApi.bossSeasons(config, environment, pageParam),
    getNextPageParam: (page) => page.nextCursor ?? undefined });
  const catalog = useInfiniteQuery({ queryKey: [...key, "catalog"], initialPageParam: null as string | null,
    queryFn: ({ pageParam }) => adminApi.bossSeasonCatalog(config, environment, pageParam),
    getNextPageParam: (page) => page.nextCursor ?? undefined, enabled: canWrite });
  const seasonId = selected ?? current.data?.current.seasonId;
  const detail = useQuery({ queryKey: [...key, "detail", seasonId], enabled: !!seasonId,
    queryFn: () => adminApi.bossSeason(config, environment, seasonId!), refetchInterval: 15000 });
  const job = useQuery({ queryKey: [...key, "job", seasonId], enabled: !!seasonId,
    queryFn: () => adminApi.bossSettlement(config, environment, seasonId!), refetchInterval: 10000 });
  const awards = useQuery({ queryKey: [...key, "awards", seasonId, awardCursor],
    queryFn: () => adminApi.bossAwards(config, environment, seasonId!, awardCursor),
    enabled: detail.data?.season.status === "CLOSED", refetchInterval: 15000 });
  const now = useServerTime(current.data?.serverNow);
  const season = detail.data?.season;
  useEffect(() => { onSeason(detail.data ? { season: detail.data.season, serverNow: detail.data.serverNow } : null); }, [detail.data, onSeason]);
  useEffect(() => { setAwardCursor(null); setReason(""); setNotice(""); }, [seasonId]);
  const lastRequest = useRef<{ signature: string; id: string }>();
  const mutation = useMutation({
    mutationFn: ({ change, requestId }: { change: Change; requestId: string }) =>
      adminApi.changeBossSeason(config, environment, change.seasonId, change.action,
        { ...change.body, requestId } as BossSeasonMutation),
    onSuccess: () => {
      setNotice("시즌 운영 설정을 저장했습니다."); setReason(""); lastRequest.current = undefined;
      void cache.invalidateQueries({ queryKey: key });
      void cache.invalidateQueries({ queryKey: ["environment", environment, "boss-ranking"] });
    },
  });
  function change(value: Change) {
    const signature = JSON.stringify(value);
    if (lastRequest.current?.signature !== signature) lastRequest.current = { signature, id: crypto.randomUUID() };
    setNotice(""); mutation.mutate({ change: value, requestId: lastRequest.current.id });
  }
  const listed = new Map<string, BossSeason>(list.data?.pages.flatMap((page) => page.items).map((item) => [item.seasonId, item]));
  if (current.data) {
    listed.set(current.data.current.seasonId, current.data.current);
    if (current.data.next) listed.set(current.data.next.seasonId, current.data.next);
  }
  const catalogItems = catalog.data?.pages.flatMap((page) => page.items) ?? [];
  const validReason = reason.trim().length >= 10;

  return <section className="panel boss-season-panel">
    <div className="section-header"><div><span className="eyebrow">SEASON OPERATIONS</span><h2>시즌 일정·정산</h2></div>
      <Link to={`/${environment}/audit`}>변경 이력</Link></div>
    {current.isLoading ? <LoadingState /> : current.error || !current.data ?
      <ErrorState error={current.error} retry={() => void current.refetch()} /> : <>
      <div className="current-strip">
        <div><span>현재 시즌</span><strong>{current.data.current.displayName}</strong></div>
        <div><span>종료 시각</span><strong>{formatKst(current.data.current.endsAt)}</strong></div>
        <div><span>서버 기준 남은 시간</span><strong>{current.data.current.endsAt > now
          ? `${Math.floor((current.data.current.endsAt - now) / 86400)}일 ${new Date(Math.max(0, current.data.current.endsAt - now) * 1000).toISOString().slice(11, 19)}`
          : "다음 시즌 준비 중"}</strong></div>
        <div><span>자동 전환·정산</span><strong>{current.data.automationEnabled ? "사용 중" : "중지됨"}</strong></div>
      </div>
      <p className="muted">기본 마감은 매월 1일 00:00 KST입니다. 최종 순위 보상은 우편으로 발행되며 30일 안에 수령할 수 있습니다.</p>
      {current.data.transitionStatus === "WAITING_NEXT" && <p role="alert" className="error-text">다음 시즌 설정을 확인해 주세요. 이전 시즌은 마감되었고 정산은 별도로 진행됩니다.</p>}
      <label htmlFor="boss-season-select">조회할 시즌</label>
      <div className="inline-form"><select id="boss-season-select" value={seasonId ?? ""} onChange={(e) => { setSelected(e.target.value); onSeason(null); }}>
        {[...listed.values()].sort((a, b) => b.sequence - a.sequence).map((item) => <option key={item.seasonId} value={item.seasonId}>
          {item.displayName} · {item.status === "ACTIVE" ? "진행" : item.status === "PLANNED" ? "예정" : "종료"}</option>)}
      </select>{list.hasNextPage && <button className="button secondary" disabled={list.isFetchingNextPage} onClick={() => void list.fetchNextPage()}>지난 시즌 더 보기</button>}</div>
      {list.error && <ErrorState error={list.error} retry={() => void list.refetch()} />}
      {detail.isLoading && <LoadingState />}
      {detail.error && <ErrorState error={detail.error} retry={() => void detail.refetch()} />}
      {season && <>
        <p>{season.displayName} · {season.bossId} · {formatKst(season.startsAt)} ~ {formatKst(season.endsAt)}</p>
        {canWrite && season.status === "ACTIVE" && season.endsAt > now && <ScheduleForm key={`${season.seasonId}:${season.version}`}
          season={season} now={now} pending={mutation.isPending} save={(body) => change({ seasonId: season.seasonId, action: "schedule", body })} />}
        {canWrite && season.status === "PLANNED" && <ConfigurationForm key={`${season.seasonId}:${season.version}`}
          season={season} items={catalogItems} pending={mutation.isPending}
          save={(body) => change({ seasonId: season.seasonId, action: "configuration", body })} />}
        {catalog.hasNextPage && <button className="text-button" onClick={() => void catalog.fetchNextPage()}>선택 가능한 설정 더 불러오기</button>}
        {canWrite && catalog.error && <ErrorState error={catalog.error} retry={() => void catalog.refetch()} />}
        <details><summary>시즌 보상표 · {season.rewardTableVersion}</summary>
          <p className="muted">고정 순위 구간을 먼저 적용하고, 나머지 순위에 상위 비율을 적용합니다. 구간 보상은 합산하지 않습니다.</p>
          <table><thead><tr><th>순위 구간</th><th>보상</th></tr></thead><tbody>{season.rewardTiers.map((tier) => <tr key={tier.tierOrder}>
            <td>{tier.rankMin ? `${tier.rankMin}~${tier.rankMax}위` : `상위 ${tier.topPercent}%`}</td>
            <td>{tier.rewards.map((reward) => `${reward.itemId === "epic_key" ? "에픽 열쇠" : "보석"} ${reward.quantity.toLocaleString()}`).join(" · ")}</td>
          </tr>)}</tbody></table></details>
      </>}
      {job.error && <ErrorState error={job.error} retry={() => void job.refetch()} />}
      {job.data && <div className="boss-settlement-status">
        <h3>{phaseLabel[job.data.settlement.phase] ?? job.data.settlement.phase}</h3>
        <p>확정 참여자 {job.data.settlement.participantCount?.toLocaleString() ?? "—"}명 · 발행 완료 {job.data.settlement.deliveredCount ?? 0} / {job.data.settlement.eligibleCount ?? 0}명 · 우편 {job.data.settlement.deliveredMailCount ?? 0} / {job.data.settlement.expectedMailCount ?? 0}건</p>
        {job.data.settlement.lastProgressAt && <small>마지막 처리: {formatKst(job.data.settlement.lastProgressAt)}</small>}
        {job.data.settlement.error && <p className="error-text" role="alert">{job.data.settlement.error}</p>}
      </div>}
      {canWrite && <div className="boss-season-controls">
        <label htmlFor="boss-operation-reason">자동화 변경·정산 재개 사유 (10자 이상)</label>
        <input id="boss-operation-reason" maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
        <div className="ranking-actions">
          <button className="button secondary" disabled={!validReason || mutation.isPending} onClick={() => {
            if (window.confirm(current.data!.automationEnabled ? "자동 시즌 전환을 중지할까요? 이미 시작한 정산은 계속 진행됩니다." : "자동 시즌 전환과 보상 정산을 활성화할까요? 지난 마감이 있으면 정산이 시작됩니다."))
              change({ seasonId: null, action: "automation", body: { expectedVersion: current.data!.version, reason: reason.trim(), enabled: !current.data!.automationEnabled } });
          }}>{current.data.automationEnabled ? "자동화 중지" : "자동화 활성화"}</button>
          {job.data?.settlement.phase === "FAILED" && <button className="button primary" disabled={!validReason || mutation.isPending} onClick={() =>
            change({ seasonId: seasonId!, action: "retry", body: { expectedVersion: job.data!.settlement.version, reason: reason.trim() } })}>실패 지점부터 재개</button>}
        </div>
      </div>}
      {mutation.error && <div role="alert" className="error-text">{mutation.error.message}<button className="text-button" onClick={() => { mutation.reset(); void cache.invalidateQueries({ queryKey: key }); }}>최신 설정 다시 조회</button></div>}
      {notice && <p className="notice success" role="status">{notice}</p>}
      {awards.error && <ErrorState error={awards.error} retry={() => void awards.refetch()} />}
      {awards.data && <details open><summary>유저별 최종 보상 결과</summary>
        {awards.data.items.length === 0 ? <p className="muted">확정 결과가 아직 없거나 참여자가 없는 시즌입니다.</p> :
          <div className="table-wrap"><table><thead><tr><th>순위 · 유저</th><th>보상</th><th>발행·수령 상태</th></tr></thead><tbody>
            {awards.data.items.map((row) => <tr key={row.playerId}><td>{row.rank}위 · {row.displayName}<small className="ranking-player-id mono">{row.playerId}</small></td>
              <td>{row.rewards.map((item) => `${item.itemId} ${item.quantity}`).join(" · ") || "보상 대상 아님"}</td>
              <td>{row.mails.map((mail) => <div key={mail.mailId}>{mailLabel[mail.status] ?? mail.status}<small className="ranking-player-id mono">{mail.mailId}</small></div>)}
                {row.deliveryStatus === "PENDING" && "발행 대기"}</td></tr>)}
          </tbody></table></div>}
        <div className="pagination"><button className="button secondary" disabled={!awardCursor} onClick={() => setAwardCursor(null)}>처음</button>
          <button className="button secondary" disabled={!awards.data.nextCursor} onClick={() => setAwardCursor(awards.data!.nextCursor)}>다음 결과</button></div>
      </details>}
    </>}
  </section>;
}

function ScheduleForm({ season, now, pending, save }: { season: BossSeason; now: number; pending: boolean; save: (body: Change["body"]) => void }) {
  const [mode, setMode] = useState(season.endMode);
  const [date, setDate] = useState(new Date((season.endsAt + 9 * 3600) * 1000).toISOString().slice(0, 19));
  const [reason, setReason] = useState("");
  const end = mode === "MONTH_END" ? nextMonthEnd(now) : new Date(date + "+09:00").getTime() / 1000;
  const valid = Number.isFinite(end) && end >= now + 300;
  return <form className="boss-season-form" onSubmit={(e) => { e.preventDefault();
    if (valid && window.confirm(`종료 시각을 ${formatKst(end)}로 변경할까요?\n다음 시즌: ${formatKst(end)} ~ ${formatKst(nextMonthEnd(end))}`))
      save({ expectedVersion: season.version, reason: reason.trim(), endMode: mode, endsAt: mode === "CUSTOM_TIME" ? end : null }); }}>
    <h3>시즌 종료일 수정</h3><div className="form-grid compact">
      <div className="field"><label htmlFor="boss-end-mode">종료 방식</label><select id="boss-end-mode" value={mode} onChange={(e) => setMode(e.target.value as typeof mode)}>
        <option value="MONTH_END">월말 기본값</option><option value="CUSTOM_TIME">이번 시즌 종료일 지정</option></select></div>
      <div className="field"><label htmlFor="boss-season-end">종료 날짜·시각 (KST)</label><input id="boss-season-end" type="datetime-local" step="1"
        value={date} disabled={mode !== "CUSTOM_TIME"} onChange={(e) => setDate(e.target.value)} /></div>
      <div className="field"><label htmlFor="boss-schedule-reason">일정 변경 사유 (10자 이상)</label><input id="boss-schedule-reason" required minLength={10} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} /></div>
    </div>
    {valid ? <p>현재 종료: {formatKst(season.endsAt)}<br />변경 후: {formatKst(end)}<br />다음 시즌: {formatKst(end)} ~ {formatKst(nextMonthEnd(end))}</p>
      : <p className="error-text">새 종료 시각은 서버 현재 시각보다 최소 5분 뒤여야 합니다.</p>}
    <button className="button primary" disabled={pending || !valid || reason.trim().length < 10}>종료일 저장</button>
  </form>;
}

function ConfigurationForm({ season, items, pending, save }: { season: BossSeason; items: { kind: string; contentId?: string; bossId?: string; rewardTableVersion?: string }[];
  pending: boolean; save: (body: Change["body"]) => void }) {
  const [content, setContent] = useState(season.contentId);
  const [rewards, setRewards] = useState(season.rewardTableVersion);
  const [reason, setReason] = useState("");
  return <form className="boss-season-form" onSubmit={(e) => { e.preventDefault(); save({ expectedVersion: season.version, reason: reason.trim(), contentId: content, rewardTableVersion: rewards }); }}>
    <h3>다음 시즌 준비</h3><div className="form-grid compact">
      <div className="field"><label htmlFor="boss-next-content">보스 콘텐츠</label><select id="boss-next-content" value={content} onChange={(e) => setContent(e.target.value)}>
        {items.filter((item) => item.kind === "CONTENT").map((item) => <option key={item.contentId} value={item.contentId}>{item.bossId} · {item.contentId}</option>)}</select></div>
      <div className="field"><label htmlFor="boss-next-rewards">보상표 버전</label><select id="boss-next-rewards" value={rewards} onChange={(e) => setRewards(e.target.value)}>
        {items.filter((item) => item.kind === "REWARD_TABLE").map((item) => <option key={item.rewardTableVersion}>{item.rewardTableVersion}</option>)}</select></div>
      <div className="field"><label htmlFor="boss-config-reason">준비 설정 변경 사유 (10자 이상)</label><input id="boss-config-reason" required minLength={10} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} /></div>
    </div><button className="button primary" disabled={pending || !content || !rewards || reason.trim().length < 10}>다음 시즌 설정 저장</button>
  </form>;
}
