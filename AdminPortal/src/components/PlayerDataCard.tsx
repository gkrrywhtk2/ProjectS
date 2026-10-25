import { useRef, useState, type FormEvent } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { AdminApiError } from "../api/client";
import { adminApi } from "../api/queries";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import type { EditablePlayerDataSection, PlayerDataAdjustment, PlayerDataSection } from "../types/api";
import { JsonSummary } from "./JsonSummary";

interface Props {
  title: string;
  value: unknown;
  playerId: string;
  section: PlayerDataSection;
  editable?: EditablePlayerDataSection;
}

export function PlayerDataCard({ title, value, playerId, section, editable }: Props) {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const { session } = useAuth();
  const client = useQueryClient();
  const [base, setBase] = useState<EditablePlayerDataSection | null>(null);
  const [json, setJson] = useState("");
  const [reason, setReason] = useState("");
  const [clientError, setClientError] = useState<string | null>(null);
  const [refreshing, setRefreshing] = useState(false);
  const request = useRef<{ signature: string; body: PlayerDataAdjustment } | null>(null);
  const canChange = session?.role === "admin";
  const queryKey = ["environment", environment, "player", playerId];
  const mutation = useMutation({
    mutationFn: (body: PlayerDataAdjustment) => adminApi.updatePlayerData(config, environment, playerId, section, body),
    retry: false,
    onSuccess: async () => {
      setBase(null);
      request.current = null;
      setClientError(null);
      await Promise.all([
        client.invalidateQueries({ queryKey }),
        client.invalidateQueries({ queryKey: ["environment", environment, "runes", playerId] }),
      ]);
    },
  });

  const begin = (source: EditablePlayerDataSection) => {
    setBase(source);
    setJson(JSON.stringify(source.value, null, 2));
    setReason("");
    setClientError(null);
    request.current = null;
    mutation.reset();
  };

  const refresh = async () => {
    setRefreshing(true);
    setClientError(null);
    try {
      const latest = await client.fetchQuery({ queryKey,
        queryFn: () => adminApi.player(config, environment, playerId), staleTime: 0 });
      const source = latest.editableData?.[section];
      if (!source) throw new Error("이 항목의 수정 원본을 불러올 수 없습니다.");
      begin(source);
    } catch (error) {
      setClientError(error instanceof Error ? error.message : "최신 원본 조회에 실패했습니다.");
    } finally { setRefreshing(false); }
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!canChange || !base || mutation.isPending || refreshing) return;
    let parsed: unknown;
    try { parsed = JSON.parse(json); }
    catch { setClientError("JSON 형식이 올바르지 않습니다. 괄호와 쉼표를 확인해 주세요."); return; }
    if (parsed === null || Array.isArray(parsed) || typeof parsed !== "object") {
      setClientError("JSON 최상위 값은 객체({})여야 합니다.");
      return;
    }
    if (reason.trim().length < 10) {
      setClientError("수정 사유를 10자 이상 입력해 주세요.");
      return;
    }
    const fields = { expectedVersion: base.version, reason: reason.trim(), value: parsed as Record<string, unknown> };
    const signature = JSON.stringify(fields);
    // A response may be lost after the server commits. Explicit retries of the
    // same edit keep their original idempotency key and version.
    if (request.current?.signature !== signature)
      request.current = { signature, body: { requestId: crypto.randomUUID(), ...fields } };
    setClientError(null);
    mutation.mutate(request.current!.body);
  };

  const error = clientError ?? (mutation.error instanceof Error ? mutation.error.message : null);
  const conflict = mutation.error instanceof AdminApiError
    && mutation.error.code === "PLAYER_DATA_VERSION_CONFLICT";
  const busy = mutation.isPending || refreshing;
  const stale = base !== null && editable !== undefined && editable.version !== base.version;

  return <article className="panel player-data-card" aria-label={`${title} 데이터`}>
    <div className="section-header"><h2>{title}</h2>
      {canChange && !base && editable && <button className="text-button" type="button"
        aria-label={`${title} JSON 수정`} onClick={() => begin(editable)}>JSON 수정</button>}
      {!canChange && <span className="muted">조회 전용</span>}
    </div>
    <JsonSummary value={value} />
    {canChange && !editable && <p className="muted player-data-help">수정 원본을 제공하지 않는 항목입니다.</p>}
    {canChange && base && <form className="player-data-form" aria-label={`${title} 데이터 수정`} noValidate onSubmit={submit}>
      <p className="muted player-data-help" id={`player-data-${section}-help`}>{environment.toUpperCase()} 서버의 실제 데이터를 변경합니다. 수정 원본 v{base.version}을 기준으로 이 영역의 JSON 전체를 저장합니다. 표시된 게임 데이터 필드를 수정해 주세요.</p>
      {stale && <p className="notice">다른 변경으로 원본 버전이 바뀌었습니다. 최신 원본을 불러와 수정 내용을 확인해 주세요.</p>}
      <div className="field"><label htmlFor={`player-data-${section}-json`}>{title} JSON</label>
        <textarea id={`player-data-${section}-json`} className="json-editor" value={json} spellCheck={false} aria-describedby={`player-data-${section}-help`}
          disabled={busy} onChange={(event) => setJson(event.target.value)} /></div>
      <div className="field"><label htmlFor={`player-data-${section}-reason`}>{title} 수정 사유 (10자 이상)</label>
        <textarea id={`player-data-${section}-reason`} value={reason} minLength={10} maxLength={500}
          disabled={busy} onChange={(event) => setReason(event.target.value)} /></div>
      {error && <div className="notice error-text" role="alert">{error}
        {conflict && <p className="player-data-help">입력한 JSON은 유지됩니다. 최신 원본을 불러오면 현재 입력을 새 원본으로 바꿉니다.</p>}
      </div>}
      <div className="form-actions player-data-actions"><button className="text-button" type="button" disabled={busy} onClick={() => void refresh()}>최신 원본 불러오기</button>
        <div><button className="button secondary" type="button" disabled={busy} onClick={() => { setBase(null); request.current = null; mutation.reset(); setClientError(null); }}>취소</button>
          <button className="button danger" type="submit" disabled={busy || stale}>{mutation.isPending ? "저장 중…" : `${title} 저장`}</button></div></div>
    </form>}
    {mutation.isSuccess && <div className="notice success" role="status">{title} 저장 완료. <Link to={`/${environment}/audit`}>감사 로그 보기 →</Link></div>}
  </article>;
}
