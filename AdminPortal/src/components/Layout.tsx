import { Link, NavLink, Outlet } from "react-router-dom";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import { dataEnvironmentName } from "./DataEnvironmentBadge";

const links = [
  ["", "대시보드"],
  ["/service-control", "서비스 제어"],
  ["/users", "유저"],
  ["/tables", "테이블"],
  ["/boss-ranking", "보스 랭킹"],
  ["/mails", "우편 발송"],
  ["/audit", "감사 로그"],
] as const;

export function Layout() {
  const auth = useAuth();
  const config = useRuntimeConfig();
  const { environment, readOnly } = useAdminEnvironment();
  return (
    <div className="app-shell">
      <aside className="sidebar">
        <div className="brand"><span className="brand-mark">S</span><span>ProjectS Admin</span></div>
        <nav className="environment-picker" aria-label="데이터 서버 선택">
          <Link
            className={environment === "dev" ? "environment-tab selected" : "environment-tab"}
            to="/dev"
            aria-current={environment === "dev" ? "true" : undefined}
          >
            <span>개발</span><small>DEV</small>
          </Link>
          {config.portalMode === "dev-only" ?
            <span className="environment-tab live unavailable" aria-disabled="true" title="라이브 서버가 연결되지 않았습니다">
              <span>라이브</span><small>준비 중</small>
            </span> :
            <Link
              className={environment === "live" ? "environment-tab live selected" : "environment-tab live"}
              to="/live"
              aria-current={environment === "live" ? "true" : undefined}
            >
              <span>라이브</span><small>LIVE</small>
            </Link>}
        </nav>
        <nav aria-label="관리자 메뉴">
          {links.map(([path, label]) => (
            <NavLink key={path} to={`/${environment}${path}`} end={path === ""}>{label}</NavLink>
          ))}
        </nav>
        <div className="account-card">
          <span className="eyebrow">{auth.session?.role ?? "no role"}</span>
          <strong>{auth.session?.email}</strong>
          <button className="text-button" type="button" onClick={auth.logout}>로그아웃</button>
        </div>
      </aside>
      <main className="main-content">
        <div className={`data-environment-banner ${environment}`} role="status">
          <strong>{dataEnvironmentName(environment)} ({environment.toUpperCase()})</strong>
          <span>{readOnly ? "라이브 데이터 조회 전용: 변경 기능은 준비 중입니다." : "현재 화면은 이 서버의 데이터와 서비스 정책을 조회합니다."}</span>
        </div>
        <Outlet />
      </main>
    </div>
  );
}
