import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useParams } from "react-router-dom";
import { useAdminEnvironment, type AdminEnvironment } from "../app/AdminEnvironmentContext";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { Time } from "../components/Time";
import type { TableCopyPreview, TablePreview, TableState } from "../types/tables";

export function TablesPage() {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const query = useQuery({ queryKey: ["environment", environment, "tables"], queryFn: () => adminApi.tables(config, environment) });
  if (query.isLoading) return <LoadingState />;
  if (query.error || !query.data) return <ErrorState error={query.error} retry={() => void query.refetch()} />;
  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} GAME TABLES</span><h1>테이블</h1></div></header>
    <p className="muted">게임 안의 비용·설정 값을 표(CSV)로 수정합니다. 게시하면 앱 업데이트나 서버 배포 없이 약 5초 안에 서버가 새 값을 사용합니다.</p>
    <section className="panel">
      <table><thead><tr><th>표</th><th>설명</th><th>게시 버전</th><th>마지막 변경</th><th>변경자</th></tr></thead>
        <tbody>{query.data.tables.map((table) => <tr key={table.tableId}>
          <td><Link to={`/${environment}/tables/${table.tableId}`}>{table.title}</Link></td>
          <td>{table.description}</td>
          <td>v{table.version}{table.hasPublished ? "" : " (기본값)"}</td>
          <td>{table.updatedAt ? <Time value={table.updatedAt} /> : "—"}</td>
          <td>{table.updatedBy ?? "—"}</td>
        </tr>)}</tbody></table>
    </section>
  </div>;
}

export function TableDetailPage() {
  const { tableId = "" } = useParams();
  const config = useRuntimeConfig();
  const auth = useAuth();
  const { environment, readOnly } = useAdminEnvironment();
  const client = useQueryClient();
  const key = ["environment", environment, "tables", tableId];
  const query = useQuery({ queryKey: key, queryFn: () => adminApi.table(config, environment, tableId) });
  const [csvText, setCsvText] = useState<string | null>(null);
  const [fileName, setFileName] = useState("");
  const [preview, setPreview] = useState<TablePreview | null>(null);
  const [reason, setReason] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [rollbackTarget, setRollbackTarget] = useState<number | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [copyPreview, setCopyPreview] = useState<TableCopyPreview | null>(null);
  const [copyReason, setCopyReason] = useState("");
  const [copyConfirmation, setCopyConfirmation] = useState("");

  const reset = () => {
    setCsvText(null); setFileName(""); setPreview(null); setReason(""); setConfirmation(""); setRollbackTarget(null);
    setCopyPreview(null); setCopyReason(""); setCopyConfirmation("");
  };
  useEffect(() => { reset(); setMessage(null); }, [environment, tableId]);

  const previewMutation = useMutation({
    mutationFn: (input: { environment: AdminEnvironment; csv: string }) => adminApi.previewTable(config, input.environment, tableId, input.csv),
    onSuccess: (result) => setPreview(result),
  });
  const onCommitted = (result: { version: number; changeCount: number; replayed: boolean; table: TableState }, env: AdminEnvironment) => {
    client.setQueryData(["environment", env, "tables", tableId], result.table);
    void client.invalidateQueries({ queryKey: ["environment", env, "tables"] });
    reset();
    setMessage(`v${result.version} 적용 완료 (변경 ${result.changeCount}건). 게임 서버는 약 5초 안에 새 값을 사용합니다.`);
  };
  const copyPreviewMutation = useMutation({
    mutationFn: (input: { environment: AdminEnvironment }) => adminApi.copyPreviewTable(config, input.environment, tableId),
    onSuccess: (result) => setCopyPreview(result),
  });
  const copyMutation = useMutation({
    mutationFn: (input: { environment: AdminEnvironment; body: Parameters<typeof adminApi.copyTableFromDev>[3] }) =>
      adminApi.copyTableFromDev(config, input.environment, tableId, input.body),
    onSuccess: (result, input) => onCommitted(result, input.environment),
  });
  const publishMutation = useMutation({
    mutationFn: (input: { environment: AdminEnvironment; body: Parameters<typeof adminApi.publishTable>[3] }) =>
      adminApi.publishTable(config, input.environment, tableId, input.body),
    onSuccess: (result, input) => onCommitted(result, input.environment),
  });
  const rollbackMutation = useMutation({
    mutationFn: (input: { environment: AdminEnvironment; body: Parameters<typeof adminApi.rollbackTable>[3] }) =>
      adminApi.rollbackTable(config, input.environment, tableId, input.body),
    onSuccess: (result, input) => onCommitted(result, input.environment),
  });

  if (query.isLoading) return <LoadingState />;
  if (query.error || !query.data) return <ErrorState error={query.error} retry={() => void query.refetch()} />;
  const state = query.data;
  const isAdmin = auth.session?.role === "admin";
  const canWrite = isAdmin && !readOnly;
  const isLive = environment === "live";
  const confirmed = !isLive || confirmation === "LIVE";
  const canPublish = canWrite && csvText !== null && preview?.valid === true && preview.changeCount > 0 && confirmed && !publishMutation.isPending;
  const error = previewMutation.error ?? publishMutation.error ?? rollbackMutation.error;
  const canCopy = isAdmin && isLive && config.liveTableCopy === true;
  const canApplyCopy = canCopy && copyPreview !== null && copyPreview.changeCount > 0
    && copyConfirmation === "LIVE" && !copyMutation.isPending;
  const copyError = copyPreviewMutation.error ?? copyMutation.error;

  const onFile = async (file: File | undefined) => {
    if (!file) return;
    const text = await file.text();
    setCsvText(text); setFileName(file.name); setPreview(null); setMessage(null);
    publishMutation.reset(); rollbackMutation.reset();
    previewMutation.mutate({ environment, csv: text });
  };
  const download = () => {
    const url = URL.createObjectURL(new Blob(["﻿" + state.csv], { type: "text/csv;charset=utf-8" }));
    const link = document.createElement("a");
    link.href = url; link.download = `${tableId}-v${state.version}.csv`; link.click();
    URL.revokeObjectURL(url);
  };

  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} GAME TABLES</span>
      <h1><Link to={`/${environment}/tables`}>테이블</Link> · {state.title}</h1></div></header>
    <p className="muted">{state.description}</p>
    <section className="current-strip">
      <div><span>게시 버전</span><strong>v{state.version}{state.hasPublished ? "" : " (기본값)"}</strong></div>
      <div><span>마지막 변경</span><strong>{state.updatedAt ? <Time value={state.updatedAt} /> : "—"}</strong></div>
      <div><span>변경자</span><strong>{state.updatedBy ?? "—"}</strong></div>
    </section>
    {message && <div className="notice success" role="status">{message} <Link to={`/${environment}/audit`}>감사 로그 보기 →</Link></div>}

    <section className="panel">
      <div className="section-header"><div><span className="eyebrow">CURRENT</span><h2>현재 적용 중인 값</h2></div>
        <button className="button secondary" type="button" onClick={download}>현재 표 CSV 다운로드</button></div>
      <CurrentView state={state} />
    </section>

    {canCopy && <section className="panel">
      <div className="section-header"><div><span className="eyebrow">COPY FROM DEV</span><h2>DEV 값으로 LIVE 맞추기</h2></div>
        <button className="button secondary" type="button" disabled={copyPreviewMutation.isPending}
          onClick={() => { setMessage(null); setCopyPreview(null); copyMutation.reset(); copyPreviewMutation.mutate({ environment }); }}>
          {copyPreviewMutation.isPending ? "비교 중…" : "DEV 값과 비교"}</button></div>
      <p className="muted">DEV에서 확인한 이 표의 값을 LIVE에 그대로 게시합니다. 비교한 뒤 적용하며, 비교 후 DEV 값이 바뀌면 적용되지 않습니다.</p>
      {copyPreview && <div>
        <div className={copyPreview.changeCount ? "notice success" : "notice"}>
          DEV v{copyPreview.sourceVersion}{copyPreview.sourceHasPublished ? "" : " (기본값)"} 기준 — {copyPreview.changeCount ? `LIVE에 변경 ${copyPreview.changeCount}건` : "LIVE가 이미 같은 값입니다"}</div>
        {copyPreview.warnings.length > 0 && <div className="notice" role="alert"><strong>확인해 주세요</strong>
          <ul>{copyPreview.warnings.map((text) => <li key={text}>{text}</li>)}</ul></div>}
        {copyPreview.diff.length > 0 && <table><thead><tr><th>항목</th><th>LIVE 현재</th><th>DEV 값</th></tr></thead>
          <tbody>{copyPreview.diff.map((item) => <tr key={item.key}><td>{item.label}</td>
            <td>{item.before.toLocaleString()}</td><td><strong>{item.after.toLocaleString()}</strong></td></tr>)}</tbody></table>}
        {copyPreview.changeCount > 0 && <>
          <div className="field"><label htmlFor="copy-reason">변경 사유 (선택)</label>
            <textarea id="copy-reason" maxLength={500} value={copyReason} onChange={(event) => setCopyReason(event.target.value)} /></div>
          <div className="field danger-field"><label htmlFor="copy-confirm">라이브 유저에게 즉시 적용됩니다. 확인을 위해 <strong>LIVE</strong> 입력</label>
            <input id="copy-confirm" value={copyConfirmation} onChange={(event) => setCopyConfirmation(event.target.value)} /></div>
          <div className="form-actions"><span>LIVE v{state.version} → DEV v{copyPreview.sourceVersion} 값</span>
            <button className="button danger" type="button" disabled={!canApplyCopy} onClick={() => copyMutation.mutate({
              environment, body: { requestId: crypto.randomUUID(), expectedVersion: state.version,
                sourceVersion: copyPreview.sourceVersion, reason: copyReason.trim() } })}>
              {copyMutation.isPending ? "적용 중…" : "DEV 값을 LIVE에 적용"}</button></div></>}
      </div>}
      {copyError && <div className="notice error-text" role="alert">{copyError.message}</div>}
    </section>}

    <section className="panel">
      <div className="section-header"><div><span className="eyebrow">UPLOAD</span><h2>엑셀(CSV)로 수정</h2></div></div>
      <ol className="muted"><li>위의 “현재 표 CSV 다운로드”로 파일을 받아 엑셀에서 값 열(amount / value)을 수정합니다.</li>
        <li>CSV(UTF-8)로 저장해서 아래에 올리면 변경 내용을 먼저 비교해서 보여줍니다.</li>
        <li>확인 후 게시하면 서버가 바로 새 값을 사용합니다. (앱 업데이트·서버 배포 불필요)</li></ol>
      {!canWrite && <div className="notice">{readOnly ? "라이브 서버는 현재 조회만 가능합니다." : "게시는 admin 역할만 할 수 있습니다. 업로드해서 변경 내용을 미리 확인하는 것은 가능합니다."}</div>}
      <div className="field"><label htmlFor="table-csv">CSV 파일</label>
        <input id="table-csv" type="file" accept=".csv,text/csv" onChange={(event) => void onFile(event.target.files?.[0])} /></div>
      {previewMutation.isPending && <LoadingState label="변경 내용을 확인하는 중" />}
      {preview && <PreviewView preview={preview} fileName={fileName} />}
      {preview?.valid && preview.changeCount > 0 && canWrite && <>
        <div className="field"><label htmlFor="table-reason">변경 사유 (선택)</label>
          <textarea id="table-reason" maxLength={500} value={reason} onChange={(event) => setReason(event.target.value)} /></div>
        {isLive && <div className="field danger-field"><label htmlFor="table-confirm">라이브 유저에게 즉시 적용됩니다. 확인을 위해 <strong>LIVE</strong> 입력</label>
          <input id="table-confirm" value={confirmation} onChange={(event) => setConfirmation(event.target.value)} /></div>}
      </>}
      {error && <div className="notice error-text" role="alert">{error.message}</div>}
      <div className="form-actions"><span>expectedVersion: <strong>{state.version}</strong></span>
        <button className="button danger" type="button" disabled={!canPublish} onClick={() => csvText !== null && publishMutation.mutate({
          environment, body: { requestId: crypto.randomUUID(), expectedVersion: state.version, csv: csvText, reason: reason.trim() } })}>
          {publishMutation.isPending ? "게시 중…" : "게시"}</button></div>
    </section>

    <section className="panel">
      <div className="section-header"><div><span className="eyebrow">HISTORY</span><h2>게시 이력</h2></div></div>
      {state.history.length === 0 ? <div className="empty-state">아직 게시 이력이 없습니다.</div> :
        <table><thead><tr><th>버전</th><th>시각</th><th>변경자</th><th>사유</th><th /></tr></thead>
          <tbody>{state.history.map((item) => <tr key={item.version}>
            <td>v{item.version}{item.version === state.version ? " (현재)" : ""}</td>
            <td>{item.updatedAt ? <Time value={item.updatedAt} /> : "—"}</td><td>{item.updatedBy ?? "—"}</td><td>{item.reason || "—"}</td>
            <td>{canWrite && item.version !== state.version && (rollbackTarget === item.version ?
              <button className="button danger" type="button" disabled={rollbackMutation.isPending} onClick={() => rollbackMutation.mutate({
                environment, body: { requestId: crypto.randomUUID(), expectedVersion: state.version, targetVersion: item.version, reason: `rollback to v${item.version}` } })}>
                {rollbackMutation.isPending ? "되돌리는 중…" : `v${item.version}로 되돌리기 확인`}</button> :
              <button className="text-button" type="button" onClick={() => setRollbackTarget(item.version)}>이 버전으로 되돌리기</button>)}</td>
          </tr>)}</tbody></table>}
    </section>
  </div>;
}

function CurrentView({ state }: { state: TableState }) {
  const view = state.view;
  if (view.kind === "levels") {
    const title = (id: string) => id.split(".").pop() ?? id;
    return <>
      <p className="muted">{view.caption ?? `값은 “해당 레벨에서 다음 레벨로 올릴 때” 드는 ${view.currency === "gold" ? "골드" : view.currency}입니다.`} 아직 게시한 적이 없으면 게임 서버의 기본값입니다.</p>
      <table><thead><tr><th>레벨</th>{view.groups.map((group) => <th key={group.id}>{group.label ?? (view.groups.length === 1 ? (view.noun ?? "비용") : title(group.id))}</th>)}</tr></thead>
        <tbody>{view.levels.map((level, index) => <tr key={level}><td>{view.noun === "보상" ? `Lv.${level}` : `Lv.${level} → ${level + 1}`}</td>
          {view.groups.map((group) => <td key={group.id}>{group.values[index]?.toLocaleString() ?? "—"}</td>)}</tr>)}</tbody></table>
    </>;
  }
  if (view.kind === "boxes") {
    const stages = [...new Set(view.boxes.map((box) => box.stageId))];
    return <>
      <p className="muted">{view.caption ?? ""} 아직 게시한 적이 없으면 게임 서버의 기본값입니다.</p>
      <table><thead><tr><th>스테이지</th>{[1, 2, 3].map((box) => <th key={box}>상자 {box}</th>)}</tr></thead>
        <tbody>{stages.map((stageId) => <tr key={stageId}><td>{stageId}</td>
          {[1, 2, 3].map((box) => {
            const found = view.boxes.find((entry) => entry.stageId === stageId && entry.box === box);
            return <td key={box}>{found ? found.items.map((item) => `${item.itemId} ×${item.count.toLocaleString()}`).join(", ") : "—"}</td>;
          })}</tr>)}</tbody></table>
    </>;
  }
  return <table><thead><tr><th>항목</th><th>key</th><th>현재 값</th><th>기본값</th><th>허용 범위</th></tr></thead>
    <tbody>{view.items.map((item) => <tr key={item.key}><td>{item.label}</td><td><code>{item.key}</code></td>
      <td><strong>{item.value.toLocaleString()}</strong> {item.unit}</td><td>{item.default.toLocaleString()}</td>
      <td>{item.min.toLocaleString()} ~ {item.max.toLocaleString()}</td></tr>)}</tbody></table>;
}

function PreviewView({ preview, fileName }: { preview: TablePreview; fileName: string }) {
  if (!preview.valid) {
    return <div className="notice error-text" role="alert"><strong>{fileName} — 수정이 필요합니다</strong>
      <ul>{preview.errors.map((text) => <li key={text}>{text}</li>)}</ul></div>;
  }
  return <div><div className={preview.changeCount ? "notice success" : "notice"}>
    <strong>{fileName}</strong> — {preview.changeCount ? `변경 ${preview.changeCount}건` : "현재 값과 같습니다 (변경 없음)"}</div>
    {preview.warnings.length > 0 && <div className="notice" role="alert"><strong>확인해 주세요</strong>
      <ul>{preview.warnings.map((text) => <li key={text}>{text}</li>)}</ul></div>}
    {preview.diff.length > 0 && <table><thead><tr><th>항목</th><th>이전</th><th>변경</th></tr></thead>
      <tbody>{preview.diff.map((item) => <tr key={item.key}><td>{item.label}</td>
        <td>{item.before.toLocaleString()}</td><td><strong>{item.after.toLocaleString()}</strong></td></tr>)}</tbody></table>}</div>;
}
