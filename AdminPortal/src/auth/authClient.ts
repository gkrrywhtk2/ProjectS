import { createRemoteJWKSet, decodeJwt, jwtVerify } from "jose";
import type { RuntimeConfig } from "../app/runtimeConfig";

const SESSION_KEY = "project-s-admin-session";
const PKCE_KEY = "project-s-admin-pkce";
const RETURN_TO_KEY = "project-s-admin-return-to";

export type AdminRole = "viewer" | "operator" | "admin";

export interface AuthSession {
  accessToken: string;
  idToken: string;
  refreshToken?: string;
  expiresAt: number;
  sub: string;
  email: string;
  groups: AdminRole[];
  role: AdminRole | null;
}

interface TokenResponse {
  access_token: string;
  id_token: string;
  refresh_token?: string;
  expires_in: number;
  token_type: string;
}

function issuer(config: RuntimeConfig): string {
  return `https://cognito-idp.${config.region}.amazonaws.com/${config.userPoolId}`;
}

function randomUrlSafe(bytes = 32): string {
  const value = new Uint8Array(bytes);
  crypto.getRandomValues(value);
  return base64Url(value);
}

function base64Url(value: Uint8Array): string {
  let binary = "";
  value.forEach((byte) => { binary += String.fromCharCode(byte); });
  return btoa(binary).replaceAll("+", "-").replaceAll("/", "_").replace(/=+$/, "");
}

async function challenge(verifier: string): Promise<string> {
  return base64Url(new Uint8Array(await crypto.subtle.digest(
    "SHA-256",
    new TextEncoder().encode(verifier),
  )));
}

function hostedUrl(config: RuntimeConfig, path: string): URL {
  return new URL(path, `${config.cognitoDomain.replace(/\/$/, "")}/`);
}

export async function beginLogin(config: RuntimeConfig, returnTo?: string): Promise<void> {
  const verifier = randomUrlSafe(64);
  const state = randomUrlSafe(24);
  sessionStorage.setItem(PKCE_KEY, JSON.stringify({ verifier, state }));
  sessionStorage.setItem(RETURN_TO_KEY, safeAdminPath(returnTo));
  const url = hostedUrl(config, "oauth2/authorize");
  url.search = new URLSearchParams({
    response_type: "code",
    client_id: config.clientId,
    redirect_uri: config.redirectUri,
    scope: "openid email profile",
    code_challenge_method: "S256",
    code_challenge: await challenge(verifier),
    state,
  }).toString();
  window.location.assign(url);
}

export async function completeLogin(config: RuntimeConfig, callbackUrl: string): Promise<AuthSession> {
  const url = new URL(callbackUrl);
  const code = url.searchParams.get("code");
  const returnedState = url.searchParams.get("state");
  const error = url.searchParams.get("error");
  const stored = readJson<{ verifier: string; state: string }>(PKCE_KEY);
  sessionStorage.removeItem(PKCE_KEY);
  if (error || !code || !stored || returnedState !== stored.state) {
    clearSession();
    throw new Error("로그인 응답을 검증하지 못했습니다. 다시 로그인해 주세요.");
  }

  const token = await tokenRequest(config, new URLSearchParams({
    grant_type: "authorization_code",
    client_id: config.clientId,
    code,
    redirect_uri: config.redirectUri,
    code_verifier: stored.verifier,
  }));
  const session = await verifiedSession(config, token);
  saveSession(session);
  return session;
}

export function readSession(): AuthSession | null {
  const session = readJson<AuthSession>(SESSION_KEY);
  if (!session || (session.expiresAt <= Math.floor(Date.now() / 1000) && !session.refreshToken)) {
    return null;
  }
  return session;
}

export async function validAccessToken(config: RuntimeConfig): Promise<string> {
  const stored = readJson<AuthSession>(SESSION_KEY);
  if (!stored) {
    throw new Error("ADMIN_AUTH_REQUIRED");
  }
  const now = Math.floor(Date.now() / 1000);
  if (stored.expiresAt > now + 60) {
    return stored.accessToken;
  }
  if (!stored.refreshToken) {
    clearSession();
    throw new Error("ADMIN_AUTH_REQUIRED");
  }
  const token = await tokenRequest(config, new URLSearchParams({
    grant_type: "refresh_token",
    client_id: config.clientId,
    refresh_token: stored.refreshToken,
  }));
  const refreshed = await verifiedSession(config, {
    ...token,
    id_token: token.id_token || stored.idToken,
    refresh_token: token.refresh_token || stored.refreshToken,
  });
  saveSession(refreshed);
  return refreshed.accessToken;
}

export function clearSession(): void {
  sessionStorage.removeItem(SESSION_KEY);
  sessionStorage.removeItem(PKCE_KEY);
  sessionStorage.removeItem(RETURN_TO_KEY);
}

export function consumeLoginReturnTo(): string {
  const path = sessionStorage.getItem(RETURN_TO_KEY);
  sessionStorage.removeItem(RETURN_TO_KEY);
  return safeAdminPath(path);
}

export function safeAdminPath(path: unknown): string {
  return typeof path === "string" && /^\/(dev|live)(?:\/|\?|$)/.test(path) ? path : "/dev";
}

export function logout(config: RuntimeConfig): void {
  clearSession();
  const url = hostedUrl(config, "logout");
  url.search = new URLSearchParams({
    client_id: config.clientId,
    logout_uri: config.logoutUri,
  }).toString();
  window.location.assign(url);
}

async function tokenRequest(config: RuntimeConfig, body: URLSearchParams): Promise<TokenResponse> {
  const response = await fetch(hostedUrl(config, "oauth2/token"), {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body,
  });
  if (!response.ok) {
    clearSession();
    throw new Error(`토큰 교환에 실패했습니다 (${response.status}).`);
  }
  return await response.json() as TokenResponse;
}

async function verifiedSession(config: RuntimeConfig, token: TokenResponse): Promise<AuthSession> {
  const expectedIssuer = issuer(config);
  const jwks = createRemoteJWKSet(new URL(`${expectedIssuer}/.well-known/jwks.json`));
  const access = await jwtVerify(token.access_token, jwks, { issuer: expectedIssuer });
  if (access.payload.token_use !== "access" || access.payload.client_id !== config.clientId) {
    throw new Error("올바르지 않은 관리자 access token입니다.");
  }
  const identity = await jwtVerify(token.id_token, jwks, {
    issuer: expectedIssuer,
    audience: config.clientId,
  });
  if (identity.payload.token_use !== "id" || access.payload.sub !== identity.payload.sub) {
    throw new Error("로그인 token claims가 일치하지 않습니다.");
  }
  const groups = normalizeGroups(access.payload["cognito:groups"]);
  const role = (["admin", "operator", "viewer"] as const).find((name) => groups.includes(name)) ?? null;
  return {
    accessToken: token.access_token,
    idToken: token.id_token,
    refreshToken: token.refresh_token,
    expiresAt: Number(access.payload.exp ?? Math.floor(Date.now() / 1000) + token.expires_in),
    sub: String(access.payload.sub),
    email: String(identity.payload.email ?? identity.payload["cognito:username"] ?? access.payload.sub),
    groups,
    role,
  };
}

function normalizeGroups(value: unknown): AdminRole[] {
  if (!Array.isArray(value)) return [];
  return value.filter((group): group is AdminRole =>
    group === "viewer" || group === "operator" || group === "admin");
}

function saveSession(session: AuthSession): void {
  sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
}

function readJson<T>(key: string): T | null {
  const value = sessionStorage.getItem(key);
  if (!value) return null;
  try {
    return JSON.parse(value) as T;
  } catch {
    sessionStorage.removeItem(key);
    return null;
  }
}

export function unsafeClaimsForTest(token: string): Record<string, unknown> {
  return decodeJwt(token);
}
