import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import { completeLogin, consumeLoginReturnTo } from "../auth/authClient";
import { LoadingState } from "../components/AsyncState";

export function AuthCallbackPage() {
  const config = useRuntimeConfig();
  const { setSession } = useAuth();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    completeLogin(config, window.location.href)
      .then((session) => {
        if (!active) return;
        setSession(session);
        navigate(session.role ? consumeLoginReturnTo() : "/forbidden", { replace: true });
      })
      .catch((reason: unknown) => {
        if (!active) return;
        setSession(null);
        setError(reason instanceof Error ? reason.message : "로그인에 실패했습니다.");
      });
    return () => { active = false; };
  }, [config, navigate, setSession]);

  if (!error) return <main className="auth-page"><LoadingState label="로그인을 확인하는 중" /></main>;
  return (
    <main className="auth-page"><section className="auth-card">
      <h1>로그인 실패</h1><p className="error-text">{error}</p>
      <button className="button primary" type="button" onClick={() => navigate("/login", { replace: true })}>다시 로그인</button>
    </section></main>
  );
}
