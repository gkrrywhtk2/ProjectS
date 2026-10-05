import { Navigate, useLocation } from "react-router-dom";
import { useAuth } from "../auth/AuthContext";
import { safeAdminPath } from "../auth/authClient";

export function LoginPage() {
  const auth = useAuth();
  const location = useLocation();
  const returnTo = safeAdminPath((location.state as { from?: unknown } | null)?.from);
  if (auth.session) return <Navigate to={returnTo} replace />;
  return (
    <main className="auth-page">
      <section className="auth-card">
        <div className="brand-mark large">S</div>
        <span className="eyebrow">OPERATIONS CONSOLE</span>
        <h1>ProjectS 관리자 포털</h1>
        <p>운영 계정과 TOTP 인증으로 로그인합니다. 개인 계정 생성은 지원하지 않습니다.</p>
        <button className="button primary full" type="button" onClick={() => void auth.login(returnTo)}>
          관리자 로그인
        </button>
      </section>
    </main>
  );
}
