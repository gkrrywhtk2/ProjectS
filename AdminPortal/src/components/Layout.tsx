import { NavLink, Outlet } from "react-router-dom";
import { useAuth } from "../auth/AuthContext";

const links = [
  ["/", "대시보드"],
  ["/service-control", "서비스 제어"],
  ["/users", "유저"],
  ["/audit", "감사 로그"],
] as const;

export function Layout() {
  const auth = useAuth();
  return (
    <div className="app-shell">
      <aside className="sidebar">
        <div className="brand"><span className="brand-mark">S</span><span>ProjectS Admin</span></div>
        <nav aria-label="관리자 메뉴">
          {links.map(([path, label]) => (
            <NavLink key={path} to={path} end={path === "/"}>{label}</NavLink>
          ))}
        </nav>
        <div className="account-card">
          <span className="eyebrow">{auth.session?.role ?? "no role"}</span>
          <strong>{auth.session?.email}</strong>
          <button className="text-button" type="button" onClick={auth.logout}>로그아웃</button>
        </div>
      </aside>
      <main className="main-content"><Outlet /></main>
    </div>
  );
}
