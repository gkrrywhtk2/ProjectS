import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Navigate, Outlet, Route, Routes, useLocation, useParams } from "react-router-dom";
import { AuthProvider, useAuth } from "../auth/AuthContext";
import { AdminEnvironmentRoute } from "./AdminEnvironmentContext";
import { Layout } from "../components/Layout";
import { AuditPage } from "../pages/AuditPage";
import { TableDetailPage, TablesPage } from "../pages/TablesPage";
import { BossRankingPage } from "../pages/BossRankingPage";
import { AuthCallbackPage } from "../pages/AuthCallbackPage";
import { DashboardPage } from "../pages/DashboardPage";
import { ForbiddenPage } from "../pages/ForbiddenPage";
import { LoginPage } from "../pages/LoginPage";
import { MailPage } from "../pages/MailPage";
import { ServiceControlPage } from "../pages/ServiceControlPage";
import { UserDetailPage } from "../pages/UserDetailPage";
import { UsersPage } from "../pages/UsersPage";

const queryClient = new QueryClient({
  defaultOptions: {
    queries: { staleTime: 15_000, retry: 1, refetchOnWindowFocus: false },
    mutations: { retry: false },
  },
});

export function App() {
  return <QueryClientProvider client={queryClient}><AuthProvider><Routes>
    <Route path="/" element={<Navigate to="/dev" replace />} />
    <Route path="/login" element={<LoginPage />} />
    <Route path="/auth/callback" element={<AuthCallbackPage />} />
    <Route path="/forbidden" element={<ForbiddenPage />} />
    <Route path="/users" element={<Navigate to="/dev/users" replace />} />
    <Route path="/users/:playerId" element={<LegacyUserDetailRedirect />} />
    <Route path="/service-control" element={<Navigate to="/dev/service-control" replace />} />
    <Route path="/audit" element={<Navigate to="/dev/audit" replace />} />
    <Route path="/mails" element={<Navigate to="/dev/mails" replace />} />
    <Route path="/boss-ranking" element={<Navigate to="/dev/boss-ranking" replace />} />
    <Route element={<RequireAdminRole />}>
      <Route path="/:environment" element={<AdminEnvironmentRoute />}>
        <Route element={<Layout />}>
          <Route index element={<DashboardPage />} />
          <Route path="service-control" element={<ServiceControlPage />} />
          <Route path="tables" element={<TablesPage />} />
          <Route path="tables/:tableId" element={<TableDetailPage />} />
          <Route path="users" element={<UsersPage />} />
          <Route path="mails" element={<MailPage />} />
          <Route path="boss-ranking" element={<BossRankingPage />} />
          <Route path="users/:playerId" element={<UserDetailPage />} />
          <Route path="audit" element={<AuditPage />} />
        </Route>
      </Route>
    </Route>
    <Route path="*" element={<Navigate to="/dev" replace />} />
  </Routes></AuthProvider></QueryClientProvider>;
}

function LegacyUserDetailRedirect() {
  const { playerId } = useParams();
  return <Navigate to={`/dev/users/${encodeURIComponent(playerId ?? "")}`} replace />;
}

function RequireAdminRole() {
  const auth = useAuth();
  const location = useLocation();
  if (!auth.session) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  if (!auth.session.role) return <Navigate to="/forbidden" replace />;
  return <Outlet />;
}
