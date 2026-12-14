/**
 * 本站 OAuth 客户端（app：MCDownload）。
 *
 * client_id 是用户给的「公钥」（base64url 字符串），授权和换 token 两步都用它。
 * 该 app 在服务端 pkce_required=true，所以 state + PKCE S256 两步都不能省；
 * 「私钥」那串不参与 token 请求，见下方说明。
 */
/** 公钥：服务端会 base64url 解码，所以按你给的编码原样发。 */
export const OAUTH_CLIENT_ID = '<your oauth client id (base64url)>';
/**
 * 你给的另一个字符串（base64url 解出来是 fc3b5a8c-...）不是换 token 时要发的东西：
 * 这个 app 是 public + pkce_required，callback.md 的 token 请求体只有
 * code / client_id / redirect_uri / code_verifier，多带 client_secret 反而会
 * 被 checkClientAuth 判成 invalid client_secret。
 */
export const OAUTH_REDIRECT_URI = 'https://mcd.wei.qzz.io/_callback/ruanhor.dpdns.org';

export const API_BASE = 'https://a.p.z.ruanhor.dpdns.org';
const AUTHORIZE_URL = 'https://account.ruanhor.dpdns.org/oauth2';
const TOKEN_URL = `${API_BASE}/oauth/token`;

const TOKEN_KEY = 'mcd-oauth-tokens';
const STATE_KEY = 'mcd-oauth-state';
const VERIFIER_KEY = 'mcd-oauth-verifier';
const RETURN_KEY = 'mcd-oauth-return';

export interface OAuthTokens {
  accessToken: string;
  refreshToken: string;
  expiresAt: number;
  scope?: string;
}

interface TokenResponse {
  token: string;
  refresh_token: string;
  expires_in: number;
  scope?: string;
}

function b64url(bytes: Uint8Array): string {
  let binary = '';
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

function randomString(bytes: number): string {
  return b64url(crypto.getRandomValues(new Uint8Array(bytes)));
}

export interface PkceChallenge {
  state: string;
  verifier: string;
  challenge: string;
}

/** state / verifier 每次授权现算；challenge 才发给授权页。 */
export async function createPkce(): Promise<PkceChallenge> {
  const state = randomString(24);
  const verifier = randomString(32);
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier)));
  return { state, verifier, challenge: b64url(digest) };
}

/** 生成授权地址，并把 state / verifier / 返回路径留在 sessionStorage。 */
export async function buildAuthorizeUrl(returnPath = '/'): Promise<string> {
  const pkce = await createPkce();
  sessionStorage.setItem(STATE_KEY, pkce.state);
  sessionStorage.setItem(VERIFIER_KEY, pkce.verifier);
  sessionStorage.setItem(RETURN_KEY, returnPath);
  const params = new URLSearchParams({
    response_type: 'code',
    client_id: OAUTH_CLIENT_ID,
    redirect_uri: OAUTH_REDIRECT_URI,
    state: pkce.state,
    scope: 'profile:read',
    code_challenge: pkce.challenge,
    code_challenge_method: 'S256',
  });
  return `${AUTHORIZE_URL}?${params.toString()}`;
}

export interface OAuthCallback {
  code: string;
  verifier: string;
  returnPath: string;
}

/** 同步校验 state 并取回 code/verifier，不发请求——首屏不等网络。 */
export function readOAuthCallback(location: Location | URL): OAuthCallback {
  const params = new URL(location.href).searchParams;
  const error = params.get('error');
  if (error) throw new Error(`OAuth 授权失败：${error} ${params.get('error_description') ?? ''}`.trim());

  const code = params.get('code');
  const state = params.get('state');
  const expected = sessionStorage.getItem(STATE_KEY);
  const verifier = sessionStorage.getItem(VERIFIER_KEY);
  const returnPath = sessionStorage.getItem(RETURN_KEY) ?? '/';
  sessionStorage.removeItem(STATE_KEY);
  sessionStorage.removeItem(VERIFIER_KEY);
  sessionStorage.removeItem(RETURN_KEY);

  if (!code || !state || !expected || state !== expected || !verifier) {
    throw new Error('OAuth state mismatch，已放弃这次回调');
  }
  return { code, verifier, returnPath };
}

/** 给回调页用：校验 state，用 code 换 token，返回来源路径。 */
export async function completeOAuthFromLocation(location: Location | URL): Promise<string> {
  const callback = readOAuthCallback(location);
  saveTokens(await exchangeCodeForToken(callback.code, callback.verifier));
  return callback.returnPath;
}

/** 用传来的 code + 客户端凭据 + PKCE verifier 换 token。 */
export async function exchangeCodeForToken(code: string, verifier: string): Promise<OAuthTokens> {
  const body = {
    code,
    client_id: OAUTH_CLIENT_ID,
    redirect_uri: OAUTH_REDIRECT_URI,
    code_verifier: verifier,
  };
  const response = await fetch(TOKEN_URL, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  const json = (await response.json()) as { code: number; data?: TokenResponse | string };
  if (!response.ok || json.code !== 200 || !json.data || typeof json.data === 'string') {
    throw new Error(`换取 token 失败：${typeof json.data === 'string' ? json.data : `code ${json.code}`}`);
  }
  return toTokens(json.data);
}

function toTokens(data: TokenResponse): OAuthTokens {
  return {
    accessToken: data.token,
    refreshToken: data.refresh_token,
    expiresAt: Date.now() + Math.max(0, data.expires_in - 60) * 1000,
    scope: data.scope,
  };
}

export function saveTokens(tokens: OAuthTokens): void {
  localStorage.setItem(TOKEN_KEY, JSON.stringify(tokens));
}

export function loadTokens(): OAuthTokens | undefined {
  try {
    const raw = localStorage.getItem(TOKEN_KEY);
    return raw ? (JSON.parse(raw) as OAuthTokens) : undefined;
  } catch {
    return undefined;
  }
}

export function clearTokens(): void {
  localStorage.removeItem(TOKEN_KEY);
}

/** refresh token 是一次性轮换的：每次都要用响应里的新值覆盖。 */
export async function refreshTokens(tokens: OAuthTokens): Promise<OAuthTokens | undefined> {
  const response = await fetch(TOKEN_URL, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      grant_type: 'refresh_token',
      refresh_token: tokens.refreshToken,
      client_id: OAUTH_CLIENT_ID,
    }),
  });
  const json = (await response.json()) as { code: number; data?: TokenResponse | string };
  if (!response.ok || json.code !== 200 || !json.data || typeof json.data === 'string') return undefined;
  const next = toTokens(json.data);
  saveTokens(next);
  return next;
}

/** 拿一个还能用的 access token；过期就先轮换。 */
export async function getValidToken(): Promise<string | undefined> {
  let tokens = loadTokens();
  if (!tokens) return undefined;
  if (Date.now() >= tokens.expiresAt) {
    const refreshed = await refreshTokens(tokens);
    if (!refreshed) {
      clearTokens();
      return undefined;
    }
    tokens = refreshed;
  }
  return tokens.accessToken;
}

/** 带 Bearer 调本站 API。 */
/** 所有 API 都只接受 OAuth 换来的 token，不再走游客额度。 */
export async function apiRequest<T>(
  path: string,
  token: string,
  init: RequestInit = {},
): Promise<T> {
  const response = await fetch(`${API_BASE}${path}`, {
    ...init,
    headers: {
      Accept: 'application/json',
      Authorization: `Bearer ${token}`,
      ...(init.headers ?? {}),
    },
  });
  const json = (await response.json()) as { code: number; data: T | string };
  if (!response.ok || json.code !== 200) {
    throw new Error(typeof json.data === 'string' ? json.data : `API 错误 ${json.code}`);
  }
  return json.data as T;
}
