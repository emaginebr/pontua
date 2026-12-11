/**
 * Sessão e chaves guardadas no aparelho (data-model.md §3, Princípio VI). Separado de
 * `authService` para o `apiClient` ler o token sem dependência circular.
 */
import type { AuthSession, OnboardingStep, UserInfo } from "../types/auth";
import { isInternalPath } from "../routes/isInternalPath";
import { isPathUnder, paths } from "../routes/paths";
import { clearPlanIntent, isLeadingIntent, readPlanIntent } from "../utils/planIntent";

/** Sessão: `{ token, expiresAt, user }` (nunca em cookie — Princípio VI). */
export const AUTH_STORAGE_KEY = "pontua:auth";
/** Última empresa usada: `{ userId, companyId }`. */
export const COMPANY_STORAGE_KEY = "pontua:company";
/** Rota a abrir depois do login (sessionStorage). */
export const RETURN_TO_STORAGE_KEY = "pontua:returnTo";
/** Token de convite a aceitar depois do login/cadastro (sessionStorage, research R-12). */
export const PENDING_INVITE_STORAGE_KEY = "pontua:pendingInvite";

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

/** Entrada pública (`/login`, `/signup*`): nunca é destino de volta depois de entrar. */
const isEntryPath = (path: string): boolean => {
  const pathname = path.split(/[?#]/)[0] ?? "";
  return isPathUnder(pathname, paths.login()) || isPathUnder(pathname, paths.signup());
};

/** Caminho interno (`isInternalPath`) que pode ser destino depois de entrar. */
const isReturnPath = (path: unknown): path is string => isInternalPath(path) && !isEntryPath(path);

/** Guarda a rota a abrir depois do login (ignora rotas públicas de entrada). */
export const saveReturnTo = (path: string): void => {
  if (!isReturnPath(path)) return;
  safeSet(sessionStorage, RETURN_TO_STORAGE_KEY, path);
};

/** Lê e apaga a rota guardada. */
export const consumeReturnTo = (): string | null => {
  const value = safeGet(sessionStorage, RETURN_TO_STORAGE_KEY);
  safeRemove(sessionStorage, RETURN_TO_STORAGE_KEY);
  return isReturnPath(value) ? value : null;
};

/**
 * Traduz a rota guardada antes da feature 009 (endereço antigo em `pontua:returnTo`) para o
 * endereço novo (contracts/ui-routes.md §2, R-05). O tradutor é baixado sob demanda (fora do
 * precache); sem ele, o valor fica como está — o endereço antigo ainda passa pelo redirecionamento.
 */
export const translateStoredReturnTo = async (): Promise<void> => {
  const value = safeGet(sessionStorage, RETURN_TO_STORAGE_KEY);
  if (!isInternalPath(value)) return;
  try {
    const { translateLegacyPath } = await import("../routes/legacy");
    const translated = translateLegacyPath(value);
    if (translated === null || translated === value) return;
    if (isReturnPath(translated)) safeSet(sessionStorage, RETURN_TO_STORAGE_KEY, translated);
    else safeRemove(sessionStorage, RETURN_TO_STORAGE_KEY);
  } catch {
    // Tradutor indisponível (sem conexão): mantém o valor antigo
  }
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

/** Rota de cada passo do assistente a partir do passo 2 (o passo 1 é `/signup`). */
export const SIGNUP_STEP_ROUTES: Record<OnboardingStep, string> = {
  verify: paths.signupVerify(),
  company: paths.signupCompany(),
  plan: paths.signupPlan(),
  payment: paths.signupPayment(),
  done: paths.signupDone(),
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
  return invite ? paths.invite(invite) : paths.app();
};

/**
 * Guarda das rotas `/signup/*` (passos 2–6): para onde redirecionar a conta, ou `null` se a rota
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
 * Destino depois de entrar/cadastrar: validação do email pendente (`/signup/verify`) →
 * convite pendente (aceito pela tela do convite; descarta a escolha de plano — colaborador não
 * paga, 006 FR-013) → passo pendente do assistente (007) → plano escolhido na landing
 * (`/subscribe`, 006 R-03, só sem assistente pendente) → rota pedida (`from`, vinda do guard; só
 * caminho interno fora de `/login` e `/signup*`) → rota guardada (`pontua:returnTo`, sessão
 * expirada) → tela inicial `/app` (os guards levam a `/welcome` sem empresa). `user` padrão = o da
 * sessão guardada.
 */
export const resolvePostLoginPath = (from?: string | null, user?: UserInfo | null): string => {
  const stored = consumeReturnTo();
  const account = user ? normalizeUserInfo(user) : (readStoredSession()?.user ?? null);
  if (account && needsEmailVerification(account)) return SIGNUP_STEP_ROUTES.verify;
  const invite = readPendingInvite();
  if (invite) {
    if (readPlanIntent()) clearPlanIntent();
    return paths.invite(invite);
  }
  const signup = account ? pendingSignupPath(account) : null;
  if (signup) return signup;
  if (isLeadingIntent(readPlanIntent())) return paths.subscribe();
  if (isReturnPath(from)) return from;
  return stored ?? paths.app();
};
