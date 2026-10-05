import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { DataEnvironmentBadge } from "../components/DataEnvironmentBadge";
import { PlayerTable } from "../components/PlayerTable";
import { StatusBadge } from "../components/StatusBadge";
import { Time } from "../components/Time";

export function DashboardPage() {
  const config = useRuntimeConfig();
  const { environment } = useAdminEnvironment();
  const query = useQuery({
    queryKey: ["environment", environment, "dashboard"],
    queryFn: () => adminApi.dashboard(config, environment),
  });
  if (query.isLoading) return <LoadingState />;
  if (query.error || !query.data) return <ErrorState error={query.error} retry={() => void query.refetch()} />;
  const { serviceControl, indexedPlayerCount, recentPlayers, dataEnvironment } = query.data;
  return <div className="page">
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} OVERVIEW</span><h1>운영 대시보드</h1><DataEnvironmentBadge environment={dataEnvironment} /></div><Time value={serviceControl.updatedAt} /></header>
    {serviceControl.mode !== "OPEN" && <div className="alert-banner"><StatusBadge mode={serviceControl.mode} /><strong>현재 게임 접근 정책이 제한 상태입니다.</strong><Link to={`/${environment}/service-control`}>확인하기</Link></div>}
    <section className="metric-grid">
      <article className="metric-card"><span>서비스 상태</span><StatusBadge mode={serviceControl.mode} /><small>Policy v{serviceControl.version}</small></article>
      <article className="metric-card"><span>인덱싱 유저</span><strong>{indexedPlayerCount.toLocaleString()}</strong><small>UserDirectory 기준</small></article>
      <article className="metric-card action-card"><span>운영 작업</span><Link className="button secondary" to={`/${environment}/service-control`}>서비스 제어</Link><Link className="text-link" to={`/${environment}/users`}>유저 조회 →</Link></article>
    </section>
    <section className="panel"><div className="section-header"><div><span className="eyebrow">RECENT PLAYERS</span><h2>최근 접속 유저</h2></div><Link className="text-link" to={`/${environment}/users`}>전체 보기 →</Link></div><PlayerTable players={recentPlayers} environment={dataEnvironment} /></section>
  </div>;
}
