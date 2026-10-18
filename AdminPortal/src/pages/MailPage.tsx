import { useEffect, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useSearchParams } from "react-router-dom";
import { z } from "zod";
import { AdminApiError } from "../api/client";
import { adminApi } from "../api/queries";
import { useAdminEnvironment, type AdminEnvironment } from "../app/AdminEnvironmentContext";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import { ErrorState, LoadingState } from "../components/AsyncState";
import type { SentMail } from "../types/api";

type Language = "ko" | "en" | "ja";
type SendRequest = Parameters<typeof adminApi.sendMail>[2];
type CancelRequest = { target: AdminEnvironment; mailId: string; requestId: string; reason: string };
type Draft = {
  scope: "ALL" | "PLAYER"; playerId: string; itemId: string; quantity: string;
  title: Record<Language, string>; body: Record<Language, string>;
  expiresLocal: string; reason: string;
};

const LANGUAGES: [Language, string][] = [["ko", "한국어"], ["en", "English"], ["ja", "日本語"]];
const PLAYER_ID = z.string().uuid();

function localDateTime(daysFromNow: number): string {
  const date = new Date(Date.now() + daysFromNow * 86400_000);
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
}

function emptyDraft(playerId = ""): Draft {
  return {
    scope: playerId ? "PLAYER" : "ALL", playerId, itemId: "", quantity: "1",
    title: { ko: "", en: "", ja: "" }, body: { ko: "", en: "", ja: "" },
    expiresLocal: localDateTime(7), reason: "",
  };
}

function requestFromDraft(draft: Draft, catalog: Set<string>): SendRequest {
  const itemId = draft.itemId.trim();
  if (!catalog.has(itemId)) throw new Error("현재 클라이언트가 지원하는 아이템 ID를 입력해 주세요.");
  const quantity = Number(draft.quantity);
  if (!Number.isInteger(quantity) || quantity < 1 || quantity > 1_000_000) throw new Error("수량은 1~1,000,000 사이 정수여야 합니다.");
  const playerId = draft.scope === "PLAYER" ? draft.playerId.trim() : null;
  if (draft.scope === "PLAYER" && !PLAYER_ID.safeParse(playerId).success) throw new Error("대상 Player ID를 확인해 주세요.");
  const expiresAt = Math.floor(new Date(draft.expiresLocal).getTime() / 1000);
  if (!Number.isFinite(expiresAt) || expiresAt < Date.now() / 1000 + 60 || expiresAt > Date.now() / 1000 + 90 * 86400) {
    throw new Error("만료 시각은 현재부터 1분~90일 사이여야 합니다.");
  }
  const title = { ...draft.title };
  const body = { ...draft.body };
  for (const [language] of LANGUAGES) {
    title[language] = title[language].trim();
    body[language] = body[language].trim();
    if (!title[language] || title[language].length > 100) throw new Error(`${language} 제목은 1~100자여야 합니다.`);
    if (!body[language] || body[language].length > 1000) throw new Error(`${language} 본문은 1~1000자여야 합니다.`);
  }
  if (draft.reason.trim().length < 10 || draft.reason.trim().length > 500) throw new Error("감사 사유는 10~500자여야 합니다.");
  return { requestId: crypto.randomUUID(), scope: draft.scope, playerId, itemId,
    quantity, title, body, expiresAt, reason: draft.reason.trim() };
}

function mailStatus(mail: SentMail, now: number): string {
  if (mail.cancelledAt != null) return "취소됨";
  if (mail.scope === "PLAYER" && mail.claimedAt != null) return "수령 완료";
  if (mail.expiresAt <= now) return "만료됨";
  return mail.scope === "ALL" ? "발송 중" : "미수령";
}

function cancelErrorMessage(error: unknown): string {
  if (error instanceof AdminApiError) {
    if (error.code === "MAIL_ALREADY_CLAIMED") return "이미 보상을 수령한 우편은 취소할 수 없습니다. 발송 내역을 다시 확인해 주세요.";
    if (error.code === "MAIL_ALREADY_CANCELLED") return "이미 취소된 우편입니다. 발송 내역을 다시 확인해 주세요.";
    if (error.code === "MAIL_EXPIRED") return "만료된 우편은 취소할 수 없습니다.";
    if (error.code === "MAIL_NOT_FOUND") return "우편을 찾을 수 없습니다.";
  }
  return error instanceof Error ? error.message : "우편 취소에 실패했습니다.";
}

export function MailPage() {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const { session } = useAuth();
  const client = useQueryClient();
  const [search] = useSearchParams();
  const prefillPlayerId = search.get("playerId") ?? "";
  const [draft, setDraft] = useState<Draft>(() => emptyDraft(prefillPlayerId));
  const [prepared, setPrepared] = useState<{ environment: AdminEnvironment; request: SendRequest } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [cursor, setCursor] = useState<string | null>(null);
  const [history, setHistory] = useState<(string | null)[]>([]);
  const [cancelSelection, setCancelSelection] = useState<{ target: AdminEnvironment; mail: SentMail } | null>(null);
  const [cancelReason, setCancelReason] = useState("");
  const [cancelRequest, setCancelRequest] = useState<CancelRequest | null>(null);
  const [cancelValidationError, setCancelValidationError] = useState<string | null>(null);
  const [cancelledMailId, setCancelledMailId] = useState<string | null>(null);
  const catalog = useQuery({ queryKey: ["environment", environment, "mail-catalog"],
    queryFn: () => adminApi.mailCatalog(config, environment) });
  const sent = useQuery({ queryKey: ["environment", environment, "mails", cursor],
    queryFn: () => adminApi.mails(config, environment, cursor) });
  const mutation = useMutation({
    mutationFn: ({ target, request }: { target: AdminEnvironment; request: SendRequest }) =>
      adminApi.sendMail(config, target, request),
    onSuccess: (_result, input) => {
      void client.invalidateQueries({ queryKey: ["environment", input.target, "mails"] });
      setPrepared(null);
      setDraft(emptyDraft(input.request.scope === "PLAYER" ? input.request.playerId ?? "" : ""));
      setError(null);
    },
  });
  const cancelMutation = useMutation({
    mutationFn: ({ target, mailId, requestId, reason }: CancelRequest) =>
      adminApi.cancelMail(config, target, mailId, { requestId, reason }),
    onSuccess: (_result, input) => {
      void client.invalidateQueries({ queryKey: ["environment", input.target, "mails"] });
      setCancelSelection(null);
      setCancelReason("");
      setCancelRequest(null);
      setCancelValidationError(null);
      setCancelledMailId(input.mailId);
    },
    onError: (_error, input) => {
      void client.invalidateQueries({ queryKey: ["environment", input.target, "mails"] });
    },
  });

  useEffect(() => {
    setDraft(emptyDraft(prefillPlayerId));
    setPrepared(null);
    setError(null);
    setCursor(null);
    setHistory([]);
    setCancelSelection(null);
    setCancelReason("");
    setCancelRequest(null);
    setCancelValidationError(null);
    setCancelledMailId(null);
    mutation.reset();
    cancelMutation.reset();
  }, [environment, prefillPlayerId]);

  const update = (next: Draft) => { setDraft(next); setPrepared(null); setError(null); };
  const submit = (event: FormEvent) => {
    event.preventDefault();
    try {
      const supported = new Set(catalog.data?.items.map((item) => item.itemId) ?? []);
      const request = requestFromDraft(draft, supported);
      const maximum = catalog.data?.items.find((item) => item.itemId === request.itemId)?.maxQuantity ?? 0;
      if (request.quantity > maximum) throw new Error(`이 아이템은 한 번에 최대 ${maximum}개까지 보낼 수 있습니다.`);
      setPrepared({ environment, request });
      setError(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "입력값을 확인해 주세요.");
    }
  };
  const canSend = session?.role === "admin";
  const selectForCancellation = (mail: SentMail) => {
    setCancelSelection({ target: environment, mail });
    setCancelReason("");
    setCancelRequest(null);
    setCancelValidationError(null);
    setCancelledMailId(null);
    cancelMutation.reset();
  };
  const confirmCancellation = (event: FormEvent) => {
    event.preventDefault();
    if (!cancelSelection || cancelSelection.target !== environment || !canSend) return;
    const reason = cancelReason.trim();
    if (reason.length < 10 || reason.length > 500) {
      setCancelValidationError("취소 사유는 10~500자여야 합니다.");
      return;
    }
    const request = cancelRequest ?? {
      target: cancelSelection.target, mailId: cancelSelection.mail.mailId,
      requestId: crypto.randomUUID(), reason,
    };
    setCancelRequest(request);
    setCancelValidationError(null);
    cancelMutation.mutate(request);
  };
  const now = Math.floor(Date.now() / 1000);

  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} MAILBOX</span><h1>우편 발송</h1></div></header>
    <form className="panel control-form" onSubmit={submit}>
      <div className="section-header"><div><span className="eyebrow">COMPOSE</span><h2>새 우편</h2></div></div>
      {!canSend && <div className="notice">우편 발송은 admin 역할만 사용할 수 있습니다.</div>}
      {catalog.isLoading ? <LoadingState /> : catalog.error ? <ErrorState error={catalog.error} retry={() => void catalog.refetch()} /> : null}
      <fieldset disabled={!canSend || !catalog.data || mutation.isPending}>
        <legend>발송 대상</legend>
        <div className="form-grid compact">
          <div className="field"><label htmlFor="mail-scope">대상</label><select id="mail-scope" value={draft.scope} onChange={(event) => update({ ...draft, scope: event.target.value as Draft["scope"] })}><option value="ALL">전체 유저</option><option value="PLAYER">특정 유저</option></select></div>
          <div className="field"><label htmlFor="mail-player">Player ID</label><input id="mail-player" className="mono" value={draft.playerId} disabled={draft.scope !== "PLAYER"} onChange={(event) => update({ ...draft, playerId: event.target.value })} placeholder="00000000-0000-0000-0000-000000000000" /></div>
        </div>
        <div className="form-grid compact">
          <div className="field"><label htmlFor="mail-item">아이템 ID</label><input id="mail-item" list="mail-items" className="mono" value={draft.itemId} onChange={(event) => update({ ...draft, itemId: event.target.value })} placeholder="gold" /><datalist id="mail-items">{catalog.data?.items.map((item) => <option key={item.itemId} value={item.itemId}>{item.itemType}</option>)}</datalist><small>서버가 제공하는 ID를 입력합니다. 새 아이템은 서버 카탈로그에 등록되면 자동 표시됩니다.</small></div>
          <div className="field"><label htmlFor="mail-quantity">수량</label><input id="mail-quantity" type="number" min="1" step="1" value={draft.quantity} onChange={(event) => update({ ...draft, quantity: event.target.value })} /></div>
        </div>
        <div className="mail-language-grid">{LANGUAGES.map(([language, label]) => <div className="mail-language" key={language}>
          <h3>{label}</h3>
          <div className="field"><label htmlFor={`mail-title-${language}`}>제목</label><input id={`mail-title-${language}`} maxLength={100} value={draft.title[language]} onChange={(event) => update({ ...draft, title: { ...draft.title, [language]: event.target.value } })} /></div>
          <div className="field"><label htmlFor={`mail-body-${language}`}>본문</label><textarea id={`mail-body-${language}`} maxLength={1000} value={draft.body[language]} onChange={(event) => update({ ...draft, body: { ...draft.body, [language]: event.target.value } })} /></div>
        </div>)}</div>
        <div className="field"><label htmlFor="mail-expiry">만료 시각</label><input id="mail-expiry" type="datetime-local" value={draft.expiresLocal} onChange={(event) => update({ ...draft, expiresLocal: event.target.value })} /></div>
        <div className="field"><label htmlFor="mail-reason">발송 사유 (감사 기록, 10자 이상)</label><textarea id="mail-reason" minLength={10} maxLength={500} value={draft.reason} onChange={(event) => update({ ...draft, reason: event.target.value })} /></div>
        <div className="form-actions"><span>실제 발송 전에 내용을 확인합니다.</span><button className="button primary" type="submit">내용 확인</button></div>
      </fieldset>
      {error && <div className="notice error-text" role="alert">{error}</div>}
      {prepared?.environment === environment && <div className="mail-preview">
        <h2>발송 확인</h2>
        <p><strong>{prepared.request.scope === "ALL" ? "전체 유저" : prepared.request.playerId}</strong>에게 <strong>{prepared.request.itemId} × {prepared.request.quantity}</strong> 발송</p>
        <p>만료: {new Date(prepared.request.expiresAt * 1000).toLocaleString()}</p>
        {LANGUAGES.map(([language, label]) => <div key={language}><strong>{label}: {prepared.request.title[language]}</strong><p>{prepared.request.body[language]}</p></div>)}
        {prepared.request.scope === "ALL" && <p className="error-text">전체 발송은 현재 계정의 모든 기존 유저에게 표시됩니다.</p>}
        <button className="button danger" type="button" disabled={!canSend || mutation.isPending} onClick={() => mutation.mutate({ target: environment, request: prepared.request })}>{mutation.isPending ? "발송 중…" : "우편 발송 확정"}</button>
      </div>}
      {mutation.error && <div className="notice error-text" role="alert">{mutation.error instanceof Error ? mutation.error.message : "발송에 실패했습니다."} 같은 내용으로 다시 시도할 수 있습니다.</div>}
      {mutation.isSuccess && <div className="notice success">우편 {mutation.data.mail.mailId} 발송 완료.</div>}
    </form>
    <section className="panel"><div className="section-header"><div><span className="eyebrow">HISTORY</span><h2>발송 내역</h2></div></div>
      {cancelledMailId && <div className="notice success" role="status">우편 {cancelledMailId} 취소 완료. 미수령자에게 더 이상 표시되지 않습니다.</div>}
      {sent.isLoading ? <LoadingState /> : sent.error || !sent.data ? <ErrorState error={sent.error} retry={() => void sent.refetch()} /> : <>
        <div className="table-wrap"><table><thead><tr><th>발송 시각</th><th>대상</th><th>아이템</th><th>한국어 제목</th><th>상태</th><th>만료</th><th>관리</th></tr></thead><tbody>
          {sent.data.items.map((mail) => {
            const canCancel = mail.sourceType !== "BOSS_SEASON" && mail.cancelledAt == null && mail.expiresAt > now &&
              (mail.scope === "ALL" || mail.claimedAt == null);
            return <tr key={mail.mailId}><td>{new Date(mail.sentAt * 1000).toLocaleString()}</td><td className="mono">{mail.scope === "ALL" ? "전체" : mail.playerId}</td><td className="mono">{mail.itemId} × {mail.quantity}</td><td>{mail.title.ko}</td><td>{mailStatus(mail, now)}</td><td>{new Date(mail.expiresAt * 1000).toLocaleString()}</td><td>{canSend && canCancel ? <button className="button secondary" type="button" disabled={cancelMutation.isPending} onClick={() => selectForCancellation(mail)}>취소</button> : <span className="muted">—</span>}</td></tr>;
          })}
        </tbody></table>{!sent.data.items.length && <div className="empty-state">발송 내역이 없습니다.</div>}</div>
        <div className="pagination"><button className="button secondary" type="button" disabled={!history.length} onClick={() => { const next = [...history]; setCursor(next.pop() ?? null); setHistory(next); }}>이전</button><button className="button secondary" type="button" disabled={!sent.data.nextCursor} onClick={() => { setHistory((current) => [...current, cursor]); setCursor(sent.data.nextCursor); }}>다음</button></div>
      </>}
      {cancelSelection?.target === environment && <form className="mail-cancel-panel" onSubmit={confirmCancellation}>
        <h3>우편 취소 확인</h3>
        <p><strong>{cancelSelection.mail.scope === "ALL" ? "전체 유저" : cancelSelection.mail.playerId}</strong> · <strong>{cancelSelection.mail.itemId} × {cancelSelection.mail.quantity}</strong> · {cancelSelection.mail.title.ko}</p>
        <p className="muted">{cancelSelection.mail.scope === "ALL"
          ? "전체 우편은 아직 수령하지 않은 유저에게만 취소됩니다. 이미 지급된 보상은 유지됩니다."
          : "대상 유저가 보상을 수령하기 전까지만 취소할 수 있습니다."}</p>
        <div className="field"><label htmlFor="mail-cancel-reason">취소 사유 (감사 기록, 10자 이상)</label><textarea id="mail-cancel-reason" minLength={10} maxLength={500} required disabled={cancelMutation.isPending} value={cancelReason} onChange={(event) => { setCancelReason(event.target.value); setCancelRequest(null); setCancelValidationError(null); cancelMutation.reset(); }} /></div>
        {cancelValidationError && <div className="notice error-text" role="alert">{cancelValidationError}</div>}
        {cancelMutation.error && <div className="notice error-text" role="alert">{cancelErrorMessage(cancelMutation.error)}</div>}
        <div className="mail-cancel-actions"><button className="button secondary" type="button" disabled={cancelMutation.isPending} onClick={() => { setCancelSelection(null); cancelMutation.reset(); }}>닫기</button><button className="button danger" type="submit" disabled={!canSend || cancelMutation.isPending}>{cancelMutation.isPending ? "취소 중…" : "우편 취소 확정"}</button></div>
      </form>}
    </section>
  </div>;
}
