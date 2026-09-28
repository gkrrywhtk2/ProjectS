import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Navigate, Outlet, Route, Routes, useLocation } from "react-router-dom";
import { AuthProvider, useAuth } from "../auth/AuthContext";
import { Layout } from "../components/Layout";
import { AuditPage } from "../pages/AuditPage";
import { AuthCallbackPage } from "../pages/AuthCallbackPage";
import { DashboardPage } from "../pages/DashboardPage";
import { ForbiddenPage } from "../pages/ForbiddenPage";
import { LoginPage } from "../pages/LoginPage";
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
    <Route path="/login" element={<LoginPage />} />
    <Route path="/auth/callback" element={<AuthCallbackPage />} />
    <Route path="/forbidden" element={<ForbiddenPage />} />
    <Route element={<RequireAdminRole />}>
      <Route element={<Layout />}>
        <Route index element={<DashboardPage />} />
        <Route path="service-control" element={<ServiceControlPage />} />
        <Route path="users" element={<UsersPage />} />
        <Route path="users/:playerId" element={<UserDetailPage />} />
        <Route path="audit" element={<AuditPage />} />
      </Route>
    </Route>
    <Route path="*" element={<Navigate to="/" replace />} />
  </Routes></AuthProvider></QueryClientProvider>;
}

function RequireAdminRole() {
  const auth = useAuth();
  const location = useLocation();
  if (!auth.session) return <Navigate to="/login" replace state={{ from: location.pathname }} />;
  if (!auth.session.role) return <Navigate to="/forbidden" replace />;
  return <Outlet />;
}
