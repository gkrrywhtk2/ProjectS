import { useAuth } from "../auth/AuthContext";

export function ForbiddenPage() {
  const auth = useAuth();
  return <main className="auth-page"><section className="auth-card">
    <span className="eyebrow">403</span><h1>접근 권한이 없습니다</h1>
    <p>viewer, operator, admin 그룹 중 하나가 필요합니다.</p>
    <button className="button primary" type="button" onClick={auth.logout}>다른 계정으로 로그인</button>
  </section></main>;
}
