import { useEffect, useState, type FormEvent } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { AdminApiError } from "../api/client";
import { adminApi } from "../api/queries";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import type { DailyLogin, PlayerDetail } from "../types/api";
import { Time } from "./Time";

interface Draft {
  nextDay: number;
  lastClaimDayKey: string;
  reason: string;
}

function previousDay(dayKey: string): string {
  return new Date(Date.parse(`${dayKey}T00:00:00Z`) - 86_400_000).toISOString().slice(0, 10);
}

function toDraft(status: DailyLogin): Draft {
  return { nextDay: status.nextDay, lastClaimDayKey: status.lastClaimDayKey, reason: "" };
}

export function DailyLoginCard({ playerId, status, onRefresh }: { playerId: string; status: DailyLogin; onRefresh: () => void }) {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const { session } = useAuth();
  const client = useQueryClient();
  const [draft, setDraft] = useState<Draft>(() => toDraft(status));
  const [clientError, setClientError] = useState<string | null>(null);
  const mutation = useMutation({
    mutationFn: (body: { requestId: string; expectedVersion: number; nextDay: number; lastClaimDayKey: string; reason: string }) =>
      adminApi.adjustDailyLogin(config, environment, playerId, body),
    retry: false,
    onSuccess: (result) => {
      client.setQueryData<PlayerDetail>(["environment", environment, "player", playerId], (current) =>
        current ? { ...current, dailyLogin: result.dailyLogin } : current);
      void client.invalidateQueries({ queryKey: ["environment", environment, "player", playerId] });
      setDraft(toDraft(result.dailyLogin));
      setClientError(null);
    },
  });

  useEffect(() => {
    setDraft(toDraft(status));
    setClientError(null);
  }, [environment, playerId, status.version, status.nextDay, status.lastClaimDayKey]);

  const canChange = session?.role === "admin";
  const completedCycle = status.nextDay === 1 && !status.claimable
    && status.lastClaimDayKey === status.serverDayKey;
  const previewClaimable = draft.lastClaimDayKey < status.serverDayKey;
  const changed = draft.nextDay !== status.nextDay || draft.lastClaimDayKey !== status.lastClaimDayKey;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!canChange) return;
    if (!changed) {
      setClientError("수정할 값을 변경해 주세요.");
      return;
    }
    if (draft.lastClaimDayKey > status.serverDayKey) {
      setClientError("마지막 수령일은 오늘 이후로 설정할 수 없습니다.");
      return;
    }
    if (draft.reason.trim().length < 10) {
      setClientError("수정 사유를 10자 이상 입력해 주세요.");
      return;
    }
    setClientError(null);
    mutation.mutate({
      requestId: crypto.randomUUID(),
      expectedVersion: status.version,
      nextDay: draft.nextDay,
      lastClaimDayKey: draft.lastClaimDayKey,
      reason: draft.reason.trim(),
    });
  };

  return <section className="panel daily-login-panel">
    <div className="section-header"><div><span className="eyebrow">KOREA TIME</span><h2>일일 출석 보상</h2></div><div className="daily-login-actions"><button className="text-button" type="button" disabled={mutation.isPending} onClick={onRefresh}>상태 새로고침</button><span className={`status-badge ${status.claimable ? "status-open" : "status-update_required"}`}>{status.claimable ? "오늘 수령 가능" : "오늘 수령 완료"}</span></div></div>
    <dl className="key-values">
      <dt>다음 수령 일차</dt><dd>{status.nextDay}일차</dd>
      <dt>마지막 수령일</dt><dd>{status.lastClaimDayKey || "수령 기록 없음"}</dd>
      <dt>서버 기준일</dt><dd>{status.serverDayKey} (KST)</dd>
      <dt>상태 버전</dt><dd>v{status.version}{!status.hasRecord ? " · 기록 없음" : ""}</dd>
      <dt>마지막 변경</dt><dd><Time value={status.updatedAt} /></dd>
    </dl>
    <div className="daily-login-days" aria-label="현재 출석 사이클">
      {Array.from({ length: 7 }, (_, index) => {
        const day = index + 1;
        const claimed = completedCycle || day < status.nextDay;
        const available = status.claimable && day === status.nextDay;
        return <div key={day} className={`daily-login-day ${claimed ? "claimed" : available ? "available" : "pending"}`}><strong>DAY {day}</strong><span>{claimed ? "진행 완료" : available ? "수령 가능" : "대기"}</span></div>;
      })}
    </div>
    <p className="muted daily-login-help">일차별 표시는 다음 수령 일차에서 계산한 현재 사이클 상태입니다. 7일차 수령 다음 한국 날짜에는 1일차부터 다시 시작합니다.</p>
    {!canChange ? <div className="notice">조회만 가능합니다. 출석 상태 수정은 admin 역할이 필요합니다.</div> :
      <form className="daily-login-form" onSubmit={submit}>
        <div className="section-header"><h3>출석 상태 수정</h3><button className="text-button" type="button" onClick={() => { setDraft(toDraft(status)); mutation.reset(); setClientError(null); }}>현재 값으로 초기화</button></div>
        <div className="form-grid compact">
          <div className="field"><label htmlFor="daily-next-day">다음 수령 일차</label><select id="daily-next-day" value={draft.nextDay} disabled={mutation.isPending} onChange={(event) => setDraft({ ...draft, nextDay: Number(event.target.value) })}>{Array.from({ length: 7 }, (_, index) => <option key={index + 1} value={index + 1}>{index + 1}일차</option>)}</select></div>
          <div className="field"><label htmlFor="daily-last-claim">마지막 수령일 (KST, 비우면 미수령)</label><input id="daily-last-claim" type="date" value={draft.lastClaimDayKey} max={status.serverDayKey} disabled={mutation.isPending} onChange={(event) => setDraft({ ...draft, lastClaimDayKey: event.target.value })} /></div>
        </div>
        <div className="daily-login-preview"><span>변경 후 오늘 상태: <strong>{previewClaimable ? `${draft.nextDay}일차 수령 가능` : "수령 완료"}</strong></span><button className="button secondary" type="button" disabled={mutation.isPending} onClick={() => setDraft({ ...draft, lastClaimDayKey: previousDay(status.serverDayKey) })}>오늘 다시 수령 가능하게</button></div>
        <p className="muted daily-login-help">아래 Wallet·Resource·Hero 상태를 확인해 중복 지급을 피하세요. 이 수정은 보상을 즉시 지급하지 않습니다. 유저가 출석창을 다시 열고 해당 일차를 터치하면 서버가 보상을 지급합니다.</p>
        <div className="field"><label htmlFor="daily-reason">수정 사유 (10자 이상)</label><textarea id="daily-reason" required minLength={10} maxLength={500} value={draft.reason} disabled={mutation.isPending} onChange={(event) => setDraft({ ...draft, reason: event.target.value })} /></div>
        {(clientError || mutation.error) && <div className="notice error-text" role="alert">{clientError ?? (mutation.error instanceof AdminApiError && mutation.error.status === 409 ? "출석 상태가 변경되었습니다. 최신 정보를 다시 확인해 주세요." : mutation.error instanceof Error ? mutation.error.message : "출석 상태 수정에 실패했습니다.")}</div>}
        {mutation.isSuccess && <div className="notice success">출석 상태 수정 완료. <Link to={`/${environment}/audit`}>감사 로그 보기 →</Link></div>}
        <div className="form-actions"><span>expectedVersion: <strong>{status.version}</strong></span><button className="button danger" type="submit" disabled={mutation.isPending || !changed}>{mutation.isPending ? "적용 중…" : "출석 상태 적용"}</button></div>
      </form>}
  </section>;
}
