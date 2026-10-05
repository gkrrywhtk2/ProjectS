import { createContext, useCallback, useContext, useMemo, useState, type PropsWithChildren } from "react";
import { useRuntimeConfig } from "../app/runtimeConfig";
import {
  beginLogin,
  clearSession,
  logout,
  readSession,
  type AuthSession,
} from "./authClient";

interface AuthValue {
  session: AuthSession | null;
  setSession: (session: AuthSession | null) => void;
  login: (returnTo?: string) => Promise<void>;
  logout: () => void;
}

const AuthContext = createContext<AuthValue | null>(null);

export function AuthProvider({ children }: PropsWithChildren) {
  const config = useRuntimeConfig();
  const [session, setSessionState] = useState<AuthSession | null>(() => readSession());
  const setSession = useCallback((next: AuthSession | null) => {
    if (!next) clearSession();
    setSessionState(next);
  }, []);
  const login = useCallback((returnTo?: string) => beginLogin(config, returnTo), [config]);
  const signOut = useCallback(() => logout(config), [config]);
  const value = useMemo<AuthValue>(() => ({
    session,
    setSession,
    login,
    logout: signOut,
  }), [login, session, setSession, signOut]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error("AuthProvider is missing.");
  return value;
}
