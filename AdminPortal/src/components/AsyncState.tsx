import { AdminApiError } from "../api/client";

export function LoadingState({ label = "불러오는 중" }: { label?: string }) {
  return <div className="state-panel" aria-live="polite"><span className="spinner" />{label}</div>;
}

export function ErrorState({ error, retry }: { error: unknown; retry?: () => void }) {
  const apiError = error instanceof AdminApiError ? error : null;
  return (
    <div className="state-panel state-error" role="alert">
      <strong>{apiError?.code ?? "요청 실패"}</strong>
      <span>{error instanceof Error ? error.message : "알 수 없는 오류가 발생했습니다."}</span>
      {apiError?.correlationId && <small>Correlation ID: {apiError.correlationId}</small>}
      {retry && <button className="button secondary" type="button" onClick={retry}>다시 시도</button>}
    </div>
  );
}
