import { useEffect, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { z } from "zod";
import { AdminApiError } from "../api/client";
import { useAdminEnvironment, type AdminEnvironment } from "../app/AdminEnvironmentContext";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { StatusBadge } from "../components/StatusBadge";
import type { ServiceControl, ServiceMode } from "../types/api";
import { LEGACY_SERVICE_CODES } from "../types/language";

const MODES: ServiceMode[] = ["OPEN", "UPDATE_REQUIRED", "SOFT_MAINTENANCE", "HARD_MAINTENANCE", "READ_ONLY"];
const PLATFORM_NAME = /^[A-Za-z][A-Za-z0-9_-]{0,31}$/;
const ADMIN_CONFIRM_MODES = new Set<ServiceMode>(["HARD_MAINTENANCE", "READ_ONLY"]);
const VersionSchema = z.string().regex(/^\d+(?:\.\d+){0,2}$/);

interface Draft {
  mode: ServiceMode;
  messages: Record<string, string>;
  useLegacyMessage: boolean;
  retryAfterSeconds: string;
  builds: Record<string, { minimumVersion: string; minimumBuild: string; storeUrl: string }>;
  graceLocal: string;
  reason: string;
  confirmation: string;
}

export function ServiceControlPage() {
  const config = useRuntimeConfig();
  const { environment, readOnly } = useAdminEnvironment();
  const client = useQueryClient();
  const serviceControlKey = ["environment", environment, "service-control"];
  const query = useQuery({
    queryKey: serviceControlKey,
    queryFn: () => adminApi.serviceControl(config, environment),
  });
  const [draft, setDraft] = useState<Draft | null>(null);
  const [draftEnvironment, setDraftEnvironment] = useState<AdminEnvironment | null>(null);
  const [clientError, setClientError] = useState<string | null>(null);
  const [newPlatform, setNewPlatform] = useState("");
  const mutation = useMutation({
    mutationFn: (input: { environment: AdminEnvironment; value: ReturnType<typeof requestFromDraft> }) =>
      adminApi.updateServiceControl(config, input.environment, input.value),
    retry: false,
    onSuccess: (result, input) => {
      const updatedServiceControlKey = ["environment", input.environment, "service-control"];
      const updatedDashboardKey = ["environment", input.environment, "dashboard"];
      client.setQueryData(updatedServiceControlKey, (
        current: typeof query.data | undefined,
      ) => current ? { ...result, permissions: current.permissions } : result);
      void client.invalidateQueries({ queryKey: updatedServiceControlKey });
      void client.invalidateQueries({ queryKey: updatedDashboardKey });
      setDraft(toDraft(result.serviceControl));
      setDraftEnvironment(input.environment);
      setClientError(null);
    },
  });

  useEffect(() => {
    mutation.reset();
    setClientError(null);
    setNewPlatform("");
  }, [environment]);

  useEffect(() => {
    if (query.data && draftEnvironment !== environment) {
      setDraft(toDraft(query.data.serviceControl));
      setDraftEnvironment(environment);
      setClientError(null);
    }
  }, [draftEnvironment, environment, query.data]);

  if (query.isLoading) return <LoadingState />;
  if (query.error || !query.data) return <ErrorState error={query.error} retry={() => void query.refetch()} />;
  if (!draft || draftEnvironment !== environment) return <LoadingState />;
  const current = query.data.serviceControl;
  const permissions = query.data.permissions;
  const canChange = !readOnly && Boolean(permissions?.canChangeServiceControl);
  const allowed = new Set(permissions?.allowedServiceControlModes ?? []);
  const canToggle = permissions?.role === "admin" && (!readOnly || config.liveServiceToggle === true);
  const submit = (event: FormEvent) => {
    event.preventDefault();
    try {
      setClientError(null);
      mutation.mutate({ environment, value: requestFromDraft(draft, current.version) });
    } catch (error) {
      setClientError(error instanceof Error ? error.message : "입력값을 확인해 주세요.");
    }
  };

  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} SERVICE POLICY</span><h1>서비스 제어</h1></div><StatusBadge mode={current.mode} /></header>
    <section className="current-strip"><div><span>현재 정책</span><strong>{current.mode}</strong></div><div><span>Version</span><strong>v{current.version}</strong></div><div><span>마지막 사유</span><strong>{current.reason || "—"}</strong></div></section>
    <ServerStateToggle current={current} environment={environment} canToggle={canToggle} readOnly={readOnly}
      pending={mutation.isPending} error={mutation.error ? mutationMessage(mutation.error) : null}
      onToggle={(mode, reason) => {
        try {
          setClientError(null);
          mutation.mutate({ environment, value: requestFromDraft({ ...toDraft(current), mode, reason, confirmation: mode }, current.version) });
        } catch (error) {
          setClientError(error instanceof Error ? error.message : "입력값을 확인해 주세요.");
        }
      }} />
    <form className="panel control-form" onSubmit={submit}>
      <div className="section-header"><div><span className="eyebrow">DRAFT</span><h2>변경안</h2></div><button className="text-button" type="button" onClick={() => setDraft(toDraft(current))}>현재 값으로 초기화</button></div>
      {!canChange && <div className="notice">{readOnly ? "라이브 서비스 정책은 현재 조회만 가능합니다." : `현재 역할(${permissions?.role ?? "viewer"})은 이 정책을 변경할 수 없습니다.`}</div>}
      <div className="field"><label htmlFor="mode">Mode</label><select id="mode" value={draft.mode} disabled={!canChange} onChange={(event) => setDraft({ ...draft, mode: event.target.value as ServiceMode })}>{MODES.map((mode) => <option key={mode} value={mode} disabled={!allowed.has(mode)}>{mode}</option>)}</select></div>
      <div className="field"><label htmlFor="message-source">점검 및 업데이트 안내</label><select id="message-source" value={draft.useLegacyMessage ? "legacy" : "local"} disabled={!canChange} onChange={(event) => setDraft({ ...draft, useLegacyMessage: event.target.value === "legacy" })}><option value="local">게임의 기본 안내 사용</option>{Object.values(draft.messages).some((text) => text.trim()) && <option value="legacy">기존 사용자 지정 안내 유지</option>}</select><small>기본 안내는 각 유저의 게임 언어에 따라 표시됩니다. 기존 사용자 지정 안내는 기본 안내로 전환하기 전까지 유지됩니다.</small></div>
      {draft.useLegacyMessage && <div className="form-grid">{Object.entries(draft.messages).filter(([, text]) => text.trim()).map(([code, text]) => <div className="field" key={code}><label>{code}</label><textarea value={text} readOnly /></div>)}</div>}
      <div className="form-grid compact"><div className="field"><label htmlFor="retry">Retry after (초)</label><input id="retry" type="number" min="30" max="86400" value={draft.retryAfterSeconds} disabled={!canChange} onChange={(event) => setDraft({ ...draft, retryAfterSeconds: event.target.value })} /></div><div className="field"><label htmlFor="grace">Settlement grace 종료</label><input id="grace" type="datetime-local" value={draft.graceLocal} disabled={!canChange || draft.mode !== "SOFT_MAINTENANCE"} onChange={(event) => setDraft({ ...draft, graceLocal: event.target.value })} /></div></div>
      <fieldset disabled={!canChange}><legend>플랫폼별 최소 버전</legend><div className="platform-grid">{Object.keys(draft.builds).map((platform) => <div className="platform-card" key={platform}><h3>{platform}</h3><label>Version<input value={draft.builds[platform].minimumVersion} onChange={(event) => setDraft(updateBuild(draft, platform, "minimumVersion", event.target.value))} /></label><label>Build<input type="number" min="0" value={draft.builds[platform].minimumBuild} onChange={(event) => setDraft(updateBuild(draft, platform, "minimumBuild", event.target.value))} /></label><label>Store URL<input type="url" placeholder="https://" value={draft.builds[platform].storeUrl} onChange={(event) => setDraft(updateBuild(draft, platform, "storeUrl", event.target.value))} /></label></div>)}</div>
        <div className="field"><label htmlFor="new-platform">플랫폼 추가</label><input id="new-platform" value={newPlatform} onChange={(event) => setNewPlatform(event.target.value)} placeholder="예: Windows" /><button type="button" className="button secondary" onClick={() => {
          const name = newPlatform.trim();
          if (!PLATFORM_NAME.test(name) || name === "Unknown" || name in draft.builds || Object.keys(draft.builds).length >= 16) {
            setClientError("플랫폼 이름을 확인해 주세요. 영문자로 시작하고 중복되지 않아야 합니다."); return;
          }
          setDraft({ ...draft, builds: { ...draft.builds, [name]: { minimumVersion: "0", minimumBuild: "0", storeUrl: "" } } });
          setNewPlatform(""); setClientError(null);
        }}>플랫폼 추가</button><small>정책을 사용하지 않으려면 Version과 Build를 0으로 설정합니다.</small></div>
      </fieldset>
      <div className="field"><label htmlFor="reason">변경 사유 (선택)</label><textarea id="reason" maxLength={500} value={draft.reason} disabled={!canChange} onChange={(event) => setDraft({ ...draft, reason: event.target.value })} /></div>
      {ADMIN_CONFIRM_MODES.has(draft.mode) && permissions?.role === "admin" && <div className="field danger-field"><label htmlFor="confirmation">확인을 위해 <strong>{draft.mode}</strong> 입력</label><input id="confirmation" value={draft.confirmation} onChange={(event) => setDraft({ ...draft, confirmation: event.target.value })} /></div>}
      {(clientError || mutation.error) && <div className="notice error-text" role="alert">{clientError ?? mutationMessage(mutation.error)}</div>}
      {mutation.isSuccess && <div className="notice success">정책 v{mutation.data.serviceControl.version} 적용 완료. <Link to={`/${environment}/audit`}>감사 로그 보기 →</Link></div>}
      <div className="form-actions"><span>expectedVersion: <strong>{current.version}</strong></span><button className="button danger" type="submit" disabled={!canChange || mutation.isPending}>{mutation.isPending ? "적용 중…" : "정책 적용"}</button></div>
    </form>
  </div>;
}

function ServerStateToggle(props: {
  current: ServiceControl;
  environment: AdminEnvironment;
  canToggle: boolean;
  readOnly: boolean;
  pending: boolean;
  error: string | null;
  onToggle: (mode: ServiceMode, reason: string) => void;
}) {
  const { current, environment, canToggle, pending } = props;
  const [confirmText, setConfirmText] = useState("");
  const isLive = environment === "live";
  const maintenance = current.mode === "HARD_MAINTENANCE";
  const open = current.mode === "OPEN";
  const target: ServiceMode = maintenance ? "OPEN" : "HARD_MAINTENANCE";
  const label = maintenance ? "서버 활성화" : "서버 점검중으로 전환";
  useEffect(() => setConfirmText(""), [environment, current.version]);
  const confirmed = !isLive || confirmText === "LIVE";
  return <section className="panel">
    <div className="section-header"><div><span className="eyebrow">SERVER STATE</span><h2>서버 상태</h2></div>
      <StatusBadge mode={current.mode} /></div>
    <p>{maintenance ? "서버 점검중: 모든 서버 요청이 차단되고, 앱은 안내 팝업 후 종료됩니다."
      : open ? "서버 활성화: 정상 서비스 중입니다."
      : `현재 정책은 ${current.mode} 입니다. 아래 버튼으로 활성화/점검중으로 전환할 수 있습니다.`}</p>
    {!canToggle && <div className="notice">{props.readOnly ? "라이브 서버 상태 전환이 비활성화되어 있습니다." : "서버 상태 전환은 admin만 할 수 있습니다."}</div>}
    {canToggle && isLive && <div className="field danger-field"><label htmlFor="toggle-confirm">LIVE 서버 상태를 바꾸려면 <strong>LIVE</strong> 입력</label>
      <input id="toggle-confirm" value={confirmText} onChange={(event) => setConfirmText(event.target.value)} /></div>}
    {props.error && <div className="notice error-text" role="alert">{props.error}</div>}
    <div className="form-actions"><span>변경은 즉시 적용되며 감사 로그에 기록됩니다.</span>
      <button type="button" className={maintenance ? "button primary" : "button danger"}
        disabled={!canToggle || pending || !confirmed}
        onClick={() => props.onToggle(target, maintenance ? "서버 활성화" : "서버 점검 시작")}>
        {pending ? "적용 중…" : label}</button></div>
  </section>;
}

function toDraft(control: ServiceControl): Draft {
  return {
    mode: control.mode,
    messages: { ...control.message },
    useLegacyMessage: Object.values(control.message).some((text) => text.trim().length > 0),
    retryAfterSeconds: String(control.retryAfterSeconds),
    builds: Object.fromEntries(Object.entries(control.minimumClientBuilds).map(([platform, policy]) => [platform, {
      minimumVersion: policy.minimumVersion,
      minimumBuild: String(policy.minimumBuild),
      storeUrl: policy.storeUrl,
    }])),
    graceLocal: control.settlementGraceEndsAt
      ? new Date(control.settlementGraceEndsAt * 1000).toISOString().slice(0, 16)
      : "",
    reason: "",
    confirmation: "",
  };
}

function updateBuild(draft: Draft, platform: string, field: keyof Draft["builds"][string], value: string): Draft {
  return { ...draft, builds: { ...draft.builds, [platform]: { ...draft.builds[platform], [field]: value } } };
}

function requestFromDraft(draft: Draft, expectedVersion: number) {
  const retry = Number(draft.retryAfterSeconds);
  if (!Number.isInteger(retry) || retry < 30 || retry > 86400) throw new Error("Retry after는 30~86400 사이 정수여야 합니다.");
  if (Object.values(draft.messages).some((text) => text.length > 500 || /[<>]/.test(text))) throw new Error("메시지는 500자 이하 plain text여야 합니다.");
  if (ADMIN_CONFIRM_MODES.has(draft.mode) && draft.confirmation !== draft.mode) throw new Error(`${draft.mode} 문자열 확인이 필요합니다.`);
  const minimumClientBuilds = Object.fromEntries(Object.keys(draft.builds).map((platform) => {
    const policy = draft.builds[platform];
    if (!VersionSchema.safeParse(policy.minimumVersion).success) throw new Error(`${platform} version 형식이 올바르지 않습니다.`);
    const build = Number(policy.minimumBuild);
    if (!Number.isInteger(build) || build < 0) throw new Error(`${platform} build는 0 이상 정수여야 합니다.`);
    if (policy.storeUrl && !policy.storeUrl.startsWith("https://")) throw new Error(`${platform} store URL은 HTTPS여야 합니다.`);
    return [platform, { minimumVersion: policy.minimumVersion, minimumBuild: build, storeUrl: policy.storeUrl.trim() }];
  })) as ServiceControl["minimumClientBuilds"];
  const grace = draft.mode === "SOFT_MAINTENANCE" && draft.graceLocal
    ? Math.floor(new Date(draft.graceLocal).getTime() / 1000)
    : null;
  if (grace !== null && (!Number.isFinite(grace) || grace <= Date.now() / 1000)) throw new Error("Grace 종료 시각은 미래여야 합니다.");
  return {
    requestId: crypto.randomUUID(),
    expectedVersion,
    mode: draft.mode,
    message: Object.fromEntries(Object.entries(draft.useLegacyMessage ? draft.messages : { ko: "", en: "" })
      .filter(([code, text]) => LEGACY_SERVICE_CODES.includes(code) || text.trim().length > 0)
      .map(([code, text]) => [code, text.trim()])),
    retryAfterSeconds: retry,
    minimumClientBuilds,
    settlementGraceEndsAt: grace,
    reason: draft.reason.trim(),
  };
}

function mutationMessage(error: unknown): string {
  if (error instanceof AdminApiError && error.status === 409) {
    return `${error.code}: 서버의 최신 값을 다시 확인한 뒤 수동으로 재적용해 주세요.`;
  }
  return error instanceof Error ? error.message : "정책 변경에 실패했습니다.";
}
