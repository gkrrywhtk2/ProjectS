import { createContext, useContext } from "react";
import { Link, Outlet, useParams } from "react-router-dom";
import { useRuntimeConfig } from "./runtimeConfig";

export type AdminEnvironment = "dev" | "live";

interface AdminEnvironmentContextValue {
  environment: AdminEnvironment;
  readOnly: boolean;
  /** Mail send/cancel is writable even while the rest of live is read-only. */
  mailReadOnly: boolean;
}

const AdminEnvironmentContext = createContext<AdminEnvironmentContextValue | null>(null);

export function AdminEnvironmentRoute() {
  const config = useRuntimeConfig();
  const { environment } = useParams();
  if (environment !== "dev" && environment !== "live") {
    return <main className="auth-page"><section className="auth-card">
      <h1>알 수 없는 데이터 서버</h1>
      <p>주소에 개발 또는 라이브 서버를 지정해 주세요.</p>
      <Link className="button primary" to="/dev">개발 서버로 이동</Link>
    </section></main>;
  }
  if (environment === "live" && config.portalMode === "dev-only") {
    return <main className="auth-page"><section className="auth-card">
      <h1>라이브 서버가 연결되지 않았습니다</h1>
      <p>이 포털은 개발 서버 데이터만 조회할 수 있습니다.</p>
      <Link className="button primary" to="/dev">개발 서버로 이동</Link>
    </section></main>;
  }
  return <AdminEnvironmentContext.Provider value={{ environment, readOnly: environment === "live" && config.liveReadOnly === true, mailReadOnly: environment === "live" && config.liveReadOnly === true && config.liveMail !== true }}><Outlet key={environment} /></AdminEnvironmentContext.Provider>;
}

export function useAdminEnvironment(): AdminEnvironmentContextValue {
  const context = useContext(AdminEnvironmentContext);
  if (!context) {
    throw new Error("Admin environment context is not available.");
  }
  return context;
}
