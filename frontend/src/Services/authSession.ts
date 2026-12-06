/**
 * Sessão e chaves guardadas no aparelho (data-model.md §3, Princípio VI). Separado de
 * `authService` para o `apiClient` ler o token sem dependência circular.
 */
import type { AuthSession, OnboardingStep, UserInfo } from "../types/auth";
import { CONTRACT_ROUTE, clearPlanIntent, isLeadingIntent, readPlanIntent } from "../utils/planIntent";

/** Sessão: `{ token, expiresAt, user }` (nunca em cookie — Princípio VI). */
export const AUTH_STORAGE_KEY = "pontua:auth";
/** Última empresa usada: `{ userId, companyId }`. */
export const COMPANY_STORAGE_KEY = "pontua:company";
/** Rota a abrir depois do login (sessionStorage). */
export const RETURN_TO_STORAGE_KEY = "pontua:returnTo";
/** Token de convite a aceitar depois do login/cadastro (sessionStorage, research R-12). */
export const PENDING_INVITE_STORAGE_KEY = "pontua:pendingInvite";
/** Volta automática do Asaas depois do pagamento com cartão (components.md §18.4). */
export const PAYMENT_RETURN_ROUTE = "/pagamento/retorno";

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;

const isSessionShape = (value: unknown): value is AuthSession =>
  isRecord(value) &&
  typeof value.token === "string" &&
  value.token.length > 0 &&
  typeof value.expiresAt === "string" &&
  isRecord(value.user) &&
  typeof value.user.userId === "number";

/** Assistente encerrado: padrão das contas antigas (contracts/api.md, feature 007). */
const LEGACY_ONBOARDING = { pending: false, step: "done", companyId: null } as const;

/**
 * Completa um usuário sem os campos da 007 (sessão gravada antes da atualização) com os valores
 * de conta antiga: sem exigência de validação e assistente encerrado.
 */
export const normalizeUserInfo = (user: UserInfo): UserInfo => {
  const raw = user as Partial<UserInfo>;
  return {
    ...user,
    emailVerified: typeof raw.emailVerified === "boolean" ? raw.emailVerified : true,
    emailVerificationRequired:
      typeof raw.emailVerificationRequired === "boolean" ? raw.emailVerificationRequired : false,
    onboarding: isRecord(raw.onboarding) ? raw.onboarding : { ...LEGACY_ONBOARDING },
  };
};

/** `true` quando a sessão já venceu (ou a data é inválida). */
export const isSessionExpired = (session: AuthSession, now: number = Date.now()): boolean => {
  const expiresAt = Date.parse(session.expiresAt);
  return Number.isNaN(expiresAt) || expiresAt <= now;
};

const safeGet = (storage: Storage, key: string): string | null => {
  try {
    return storage.getItem(key);
  } catch {
    return null;
  }
};

const safeSet = (storage: Storage, key: string, value: string): void => {
  try {
    storage.setItem(key, value);
  } catch {
    // Armazenamento negado (modo privado, cota): segue só em memória
  }
};

const safeRemove = (storage: Storage, key: string): void => {
  try {
    storage.removeItem(key);
  } catch {
    // no-op
  }
};

/** Remove a sessão. */
export const clearStoredSession = (): void => safeRemove(localStorage, AUTH_STORAGE_KEY);

/** Grava a sessão. */
export const writeStoredSession = (session: AuthSession): void =>
  safeSet(localStorage, AUTH_STORAGE_KEY, JSON.stringify(session));

/** Lê a sessão; vencida, corrompida ou com formato inesperado é removida (`null`). */
export const readStoredSession = (now: number = Date.now()): AuthSession | null => {
  const raw = safeGet(localStorage, AUTH_STORAGE_KEY);
  if (raw === null) return null;
  try {
    const parsed: unknown = JSON.parse(raw);
    if (!isSessionShape(parsed) || isSessionExpired(parsed, now)) {
      clearStoredSession();
      return null;
    }
    return { ...parsed, user: normalizeUserInfo(parsed.user) };
  } catch {
    clearStoredSession();
    return null;
  }
};

/** Token da sessão válida, ou `null`. */
export const getStoredToken = (): string | null => readStoredSession()?.token ?? null;

/** Remove a empresa ativa guardada. */
export const clearStoredCompany = (): void => safeRemove(localStorage, COMPANY_STORAGE_KEY);

/** Rota interna segura (começa com "/" e não é protocolo-relativa). */
export const isSafeInternalPath = (path: string | null | undefined): path is string =>
  typeof path === "string" && path.startsWith("/") && !path.startsWith("//");

/** Guarda a rota a abrir depois do login (ignora rotas públicas de entrada). */
export const saveReturnTo = (path: string): void => {
  if (!isSafeInternalPath(path)) return;
  if (path.startsWith("/entrar") || path.startsWith("/cadastro")) return;
  safeSet(sessionStorage, RETURN_TO_STORAGE_KEY, path);
};

/** Lê e apaga a rota guardada. */
export const consumeReturnTo = (): string | null => {
  const value = safeGet(sessionStorage, RETURN_TO_STORAGE_KEY);
  safeRemove(sessionStorage, RETURN_TO_STORAGE_KEY);
  return isSafeInternalPath(value) ? value : null;
};

/** Guarda o token do convite a aceitar depois de entrar. */
export const savePendingInvite = (token: string): void => safeSet(sessionStorage, PENDING_INVITE_STORAGE_KEY, token);

/** Token do convite pendente, sem apagar. */
export const readPendingInvite = (): string | null => {
  const value = safeGet(sessionStorage, PENDING_INVITE_STORAGE_KEY);
  return value && value.trim().length > 0 ? value.trim() : null;
};

/** Apaga o convite pendente. */
export const clearPendingInvite = (): void => safeRemove(sessionStorage, PENDING_INVITE_STORAGE_KEY);

// ---------------------------------------------------------------------------
// Assistente de cadastro (feature 007, research R-08, contracts/ui-routes.md)
// ---------------------------------------------------------------------------

/** Rota de cada passo do assistente a partir do passo 2 (o passo 1 é `/cadastro`). */
export const SIGNUP_STEP_ROUTES: Record<OnboardingStep, string> = {
  verify: "/cadastro/verificar",
  company: "/cadastro/empresa",
  plan: "/cadastro/plano",
  payment: "/cadastro/pagamento",
  done: "/cadastro/concluir",
};

/** Ordem das rotas dos passos 2–6 (índice 2+ = passos 4–6, navegáveis entre si). */
const SIGNUP_ORDER = Object.values(SIGNUP_STEP_ROUTES);

/** A conta precisa validar o email antes de usar o app. */
export const needsEmailVerification = (user: UserInfo): boolean =>
  user.emailVerificationRequired && !user.emailVerified;

/** Passo pendente do assistente (`null` = nada pendente: validação feita e assistente encerrado). */
export const pendingSignupPath = (user: UserInfo): string | null => {
  if (needsEmailVerification(user)) return SIGNUP_STEP_ROUTES.verify;
  if (!user.onboarding.pending) return null;
  // `verify` com o email já validado (sessão ainda não atualizada) segue para a empresa
  return SIGNUP_STEP_ROUTES[user.onboarding.step === "verify" ? "company" : user.onboarding.step];
};

/** Fora do assistente: convite pendente (sem consumir) ou a tela de ponto. */
const afterSignupPath = (): string => {
  const invite = readPendingInvite();
  return invite ? `/convite/${encodeURIComponent(invite)}` : "/";
};

/**
 * Guarda das rotas `/cadastro/*` (passos 2–6): para onde redirecionar a conta, ou `null` se a rota
 * vale. Validação pendente e empresa só no próprio passo; com a empresa criada, os passos 4–6
 * (plano, pagamento, conclusão) são navegáveis entre si. Assistente encerrado → convite/ponto.
 */
export const signupRedirect = (user: UserInfo, pathname: string): string | null => {
  const pending = pendingSignupPath(user);
  if (pending === null) return afterSignupPath();
  if (pending === SIGNUP_STEP_ROUTES.verify || pending === SIGNUP_STEP_ROUTES.company) {
    return pathname === pending ? null : pending;
  }
  return SIGNUP_ORDER.indexOf(pathname) >= 2 ? null : pending;
};

/**
 * Destino depois de entrar/cadastrar: validação do email pendente (`/cadastro/verificar`) →
 * convite pendente (aceito pela tela do convite; descarta a escolha de plano — colaborador não
 * paga, 006 FR-013) → passo pendente do assistente (007) → plano escolhido na landing
 * (`/contratar`, 006 R-03, só sem assistente pendente) → rota pedida (`from`, vinda do guard) →
 * rota guardada (`pontua:returnTo`, sessão expirada) → tela de ponto (os guards levam a
 * `/bem-vindo` sem empresa). `user` padrão = o da sessão guardada.
 */
export const resolvePostLoginPath = (from?: string | null, user?: UserInfo | null): string => {
  const stored = consumeReturnTo();
  const account = user ? normalizeUserInfo(user) : (readStoredSession()?.user ?? null);
  if (account && needsEmailVerification(account)) return SIGNUP_STEP_ROUTES.verify;
  const invite = readPendingInvite();
  if (invite) {
    if (readPlanIntent()) clearPlanIntent();
    return `/convite/${encodeURIComponent(invite)}`;
  }
  const signup = account ? pendingSignupPath(account) : null;
  // Volta do Asaas com a sessão expirada: depois de entrar, a conferência do pagamento vem antes do
  // passo pendente (só a partir do plano — validação e empresa vêm antes de qualquer cobrança)
  if (
    signup &&
    from === PAYMENT_RETURN_ROUTE &&
    signup !== SIGNUP_STEP_ROUTES.verify &&
    signup !== SIGNUP_STEP_ROUTES.company
  ) {
    return from;
  }
  if (signup) return signup;
  if (isLeadingIntent(readPlanIntent())) return CONTRACT_ROUTE;
  if (isSafeInternalPath(from) && !from.startsWith("/entrar") && !from.startsWith("/cadastro")) return from;
  return stored ?? "/";
};
