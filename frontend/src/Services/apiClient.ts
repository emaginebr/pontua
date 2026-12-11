/**
 * Cliente HTTP da API do Pontua (research R-03, R-07, R-08).
 * - A API devolve o DTO em sucesso e o envelope `{ sucesso, mensagem, erros }` só em erro:
 *   não-2xx vira `ApiError(status, mensagem, erros)` (ajuste documentado da skill
 *   `react-architecture`: em vez de checar `result.sucesso`, checa-se `response.ok`).
 * - Falha de rede ou 10 s sem resposta → `ApiError(0, …)` e conectividade "offline".
 * - Escrita com a conectividade offline é recusada antes do `fetch` (exceto `allowOffline`).
 * - `cache: "network-first"` (GET autenticado): grava 2xx no `offlineCache` e, sem rede,
 *   devolve o dado guardado com `stale: true` e `fetchedAt`.
 * - Header `Date` de toda resposta alimenta o `serverOffset` (relógio oficial).
 */
import i18n from "../i18n";
import type { ApiFieldError, FreshnessInfo } from "../types/common";
import type { PaymentDetailInfo } from "../types/payment";
import type { DowngradeGap, PlanLimitCode } from "../types/plan";
import { getStoredToken, readStoredSession } from "./authSession";
import { offlineCache } from "./offlineCache";

/** URL base da API, sem barra no fim (vazio = mesma origem). */
export const API_URL = (import.meta.env.VITE_API_URL ?? "").replace(/\/+$/, "");
/** Tempo máximo sem resposta antes de tratar como falha de rede. */
export const REQUEST_TIMEOUT_MS = 10_000;
/** Status usado em falhas de rede/timeout/offline. */
export const NETWORK_ERROR_STATUS = 0;

/** Campos opcionais do envelope de erro (feature 004). */
export interface ApiErrorExtras {
  /** `codigo` do envelope (ex.: `plan_limit_teams`) */
  codigo?: string;
  /** `gap` do 422 `plan_downgrade_blocked` */
  gap?: DowngradeGap;
  /** Segundos até poder tentar de novo (429, feature 007) */
  retryAfterSeconds?: number;
  /** Tentativas restantes (400 `verification_code_invalid`, feature 007) */
  attemptsLeft?: number;
  /**
   * `dados` do envelope (008): a cobrança (`PaymentDetailInfo`) no 402 `payment_refused` e no 409
   * `payment_pending`. Sem tipo fixo aqui: leia com `paymentOfError`.
   */
  dados?: unknown;
}

/** Erro de chamada à API com a mensagem e os erros por campo do envelope. */
export class ApiError extends Error {
  readonly status: number;
  readonly mensagem: string;
  readonly erros: ApiFieldError[];
  /** Falha por falta de conexão (rede, timeout ou bloqueio offline) */
  readonly offline: boolean;
  /** Código de negócio do envelope (ausente nos erros sem código) */
  readonly codigo?: string;
  /** Diferença do downgrade bloqueado */
  readonly gap?: DowngradeGap;
  /** Segundos até poder tentar de novo (429) */
  readonly retryAfterSeconds?: number;
  /** Tentativas restantes do código de validação */
  readonly attemptsLeft?: number;
  /** `dados` do envelope (cobrança no 402/409 de pagamento) */
  readonly dados?: unknown;

  constructor(status: number, mensagem: string, erros: ApiFieldError[] = [], offline = false, extras: ApiErrorExtras = {}) {
    super(mensagem);
    this.name = "ApiError";
    this.status = status;
    this.mensagem = mensagem;
    this.erros = erros;
    this.offline = offline;
    if (extras.codigo !== undefined) this.codigo = extras.codigo;
    if (extras.gap !== undefined) this.gap = extras.gap;
    if (extras.retryAfterSeconds !== undefined) this.retryAfterSeconds = extras.retryAfterSeconds;
    if (extras.attemptsLeft !== undefined) this.attemptsLeft = extras.attemptsLeft;
    if (extras.dados !== undefined && extras.dados !== null) this.dados = extras.dados;
  }

  /** Mensagem do erro de um campo (comparação sem diferenciar maiúsculas). */
  fieldError(campo: string): string | undefined {
    const target = campo.toLowerCase();
    return this.erros.find((item) => item.campo.toLowerCase() === target)?.mensagem;
  }
}

export const isApiError = (value: unknown): value is ApiError => value instanceof ApiError;

/** Recusa por limite do plano (422 `plan_limit_teams`/`plan_limit_members`/`plan_limit_positions`). */
export type PlanLimitApiError = ApiError & { codigo: PlanLimitCode };

const PLAN_LIMIT_CODES: readonly string[] = ["plan_limit_teams", "plan_limit_members", "plan_limit_positions"];

/**
 * `true` para recusa por limite do plano — a tela mostra `PlanLimitError` (mensagem + caminho de
 * upgrade) em linha, em vez do tratamento de erro genérico (components.md §13.4).
 */
export const isPlanLimitError = (value: unknown): value is PlanLimitApiError =>
  isApiError(value) && value.codigo !== undefined && PLAN_LIMIT_CODES.includes(value.codigo);

/**
 * `true` para recusa por cargo arquivado (422 `position_archived`: renomear, salvar jornada,
 * criar convite, trocar cargo e reativar membro — adendo de cargos da 004).
 */
export const isPositionArchivedError = (value: unknown): value is ApiError =>
  isApiError(value) && value.codigo === "position_archived";

/**
 * Códigos de negócio da feature 005 (contracts/api.md › Envelope de erro): empresa bloqueada por
 * falta de pagamento (422) e dados de cobrança ausentes (422).
 */
export const COMPANY_BLOCKED = "company_blocked";
export const BILLING_PROFILE_REQUIRED = "billing_profile_required";

/**
 * Códigos de pagamento da 008 (specs/008-pagamento-padrao-skill/contracts/api.md › Códigos de
 * erro). As mensagens vêm fixas e neutras da API: mostre `mensagem` como está.
 */
/** 503: pagamento desligado ou fora do ar; nada foi gravado como pendente */
export const PAYMENT_UNAVAILABLE = "payment_unavailable";
/** 402: cartão (digitado ou salvo) recusado; `dados` traz a cobrança `declined` */
export const PAYMENT_REFUSED = "payment_refused";
/** 409: já existe cobrança aguardando para esta contratação; `dados` traz a pendente */
export const PAYMENT_PENDING = "payment_pending";
/** 400: dados do cartão rejeitados (não é recusa; não reenviar igual) */
export const CARD_INVALID = "card_invalid";
/** 400: sem cartão salvo, ou o salvo não vale para os dados de cobrança atuais */
export const SAVED_CARD_UNAVAILABLE = "saved_card_unavailable";
/** 400: CPF/CNPJ ou dados de cobrança recusados ao gerar a cobrança */
export const PAYER_INVALID = "payer_invalid";
/** 422: só cobrança pendente pode ser paga */
export const PAYMENT_NOT_PAYABLE = "payment_not_payable";

/** `true` quando o erro tem o `codigo` informado. */
export const hasErrorCode = (value: unknown, codigo: string): value is ApiError =>
  isApiError(value) && value.codigo === codigo;

/** 422 `company_blocked`: ação recusada com a empresa inadimplente (mensagem por papel). */
export const isCompanyBlockedError = (value: unknown): value is ApiError => hasErrorCode(value, COMPANY_BLOCKED);

/** 422 `billing_profile_required`: contratar sem dados de cobrança. */
export const isBillingProfileRequiredError = (value: unknown): value is ApiError =>
  hasErrorCode(value, BILLING_PROFILE_REQUIRED);

/** 503 `payment_unavailable`: pagamento desligado ou indisponível; nada mudou. */
export const isPaymentUnavailableError = (value: unknown): value is ApiError => hasErrorCode(value, PAYMENT_UNAVAILABLE);

/** 402 `payment_refused`: cartão (digitado ou salvo) recusado. */
export const isPaymentRefusedError = (value: unknown): value is ApiError => hasErrorCode(value, PAYMENT_REFUSED);

/** 409 `payment_pending`: já há cobrança aguardando (a pendente vem em `dados`). */
export const isPaymentPendingError = (value: unknown): value is ApiError => hasErrorCode(value, PAYMENT_PENDING);

/** 400 `card_invalid`: dados do cartão rejeitados; não reenviar os mesmos dados. */
export const isCardInvalidError = (value: unknown): value is ApiError => hasErrorCode(value, CARD_INVALID);

/** 400 `saved_card_unavailable`: recarregar o cartão salvo e abrir o formulário de outro cartão. */
export const isSavedCardUnavailableError = (value: unknown): value is ApiError =>
  hasErrorCode(value, SAVED_CARD_UNAVAILABLE);

/** 400 `payer_invalid`: conferir CPF/CNPJ e dados de cobrança. */
export const isPayerInvalidError = (value: unknown): value is ApiError => hasErrorCode(value, PAYER_INVALID);

/** 422 `payment_not_payable`: a cobrança não está mais pendente. */
export const isPaymentNotPayableError = (value: unknown): value is ApiError =>
  hasErrorCode(value, PAYMENT_NOT_PAYABLE);

/**
 * Cobrança (`PaymentDetailInfo`) trazida em `dados` pelo 402 `payment_refused` e pelo 409
 * `payment_pending`; `null` nos demais erros ou quando `dados` não tem a forma esperada.
 */
export const paymentOfError = (value: unknown): PaymentDetailInfo | null => {
  if (!isApiError(value) || !isRecord(value.dados)) return null;
  const dados = value.dados;
  return typeof dados.paymentId === "number" && typeof dados.status === "string"
    ? (dados as unknown as PaymentDetailInfo)
    : null;
};

/**
 * Feature 007 (contracts/api.md): token com `email_verified=false` fora de `api/auth/*` → 403.
 * Os guardas levam a `/cadastro/verificar`.
 */
export const EMAIL_NOT_VERIFIED = "email_not_verified";

/** 403 `email_not_verified`: a conta precisa validar o email antes de usar o app. */
export type EmailNotVerifiedApiError = ApiError & { status: 403; codigo: typeof EMAIL_NOT_VERIFIED };

export const isEmailNotVerifiedError = (value: unknown): value is EmailNotVerifiedApiError =>
  isApiError(value) && value.status === 403 && value.codigo === EMAIL_NOT_VERIFIED;

/** 429 com `retryAfterSeconds` (reenvio de código, limite por hora, reenvio de convite). */
export type RateLimitedApiError = ApiError & { status: 429; retryAfterSeconds: number };

export const isRateLimitedError = (value: unknown): value is RateLimitedApiError =>
  isApiError(value) && value.status === 429 && typeof value.retryAfterSeconds === "number";

/** Mensagem amigável de qualquer erro (para `error` dos contexts e toasts). */
export const toErrorMessage = (err: unknown): string => {
  if (isApiError(err)) return err.mensagem;
  if (err instanceof Error && err.message) return err.message;
  return i18n.t("erros:generico");
};

/** Converte `erros[]` da API em mapa `campo → mensagem` (campos em minúsculas). */
export const fieldErrorsOf = (err: unknown): Record<string, string> => {
  if (!isApiError(err)) return {};
  return err.erros.reduce<Record<string, string>>((acc, item) => {
    const key = item.campo.trim().toLowerCase();
    if (key && !(key in acc)) acc[key] = item.mensagem;
    return acc;
  }, {});
};

// ---------------------------------------------------------------------------
// Callbacks globais (AuthContext e ConnectivityContext)
// ---------------------------------------------------------------------------

/** Resultado de rede de uma chamada. */
export interface NetworkResult {
  /** `true` quando houve qualquer resposta HTTP */
  online: boolean;
  /** Diferença servidor − aparelho (ms), quando a resposta trouxe o header `Date` */
  serverOffset?: number;
}

type UnauthorizedHandler = () => void;
type EmailNotVerifiedHandler = () => void;
type NetworkResultListener = (result: NetworkResult) => void;

let unauthorizedHandler: UnauthorizedHandler | null = null;
let emailNotVerifiedHandler: EmailNotVerifiedHandler | null = null;
const networkListeners = new Set<NetworkResultListener>();
/** Último resultado de rede conhecido (bloqueio de escrita offline). */
let lastNetworkOnline = true;

/** Registra (ou remove, com `null`) o handler de 401 em chamadas autenticadas. */
export const setUnauthorizedHandler = (handler: UnauthorizedHandler | null): void => {
  unauthorizedHandler = handler;
};

/**
 * Registra (ou remove, com `null`) o handler de 403 `email_not_verified` em chamadas
 * autenticadas: o `AuthContext` marca a conta como não validada e os guardas redirecionam.
 */
export const setEmailNotVerifiedHandler = (handler: EmailNotVerifiedHandler | null): void => {
  emailNotVerifiedHandler = handler;
};

/** Assina os resultados de rede; devolve a função que cancela. */
export const addNetworkResultListener = (listener: NetworkResultListener): (() => void) => {
  networkListeners.add(listener);
  return () => {
    networkListeners.delete(listener);
  };
};

/** `true` quando o app se considera sem conexão. */
export const isOfflineNow = (): boolean =>
  (typeof navigator !== "undefined" && navigator.onLine === false) || !lastNetworkOnline;

/** Restaura o estado do módulo (testes). */
export const resetApiClientState = (): void => {
  lastNetworkOnline = true;
  unauthorizedHandler = null;
  emailNotVerifiedHandler = null;
  networkListeners.clear();
};

const emitNetworkResult = (result: NetworkResult): void => {
  lastNetworkOnline = result.online;
  networkListeners.forEach((listener) => listener(result));
};

const readServerOffset = (response: Response): number | undefined => {
  const header = response.headers.get("Date");
  if (!header) return undefined;
  const serverTime = Date.parse(header);
  return Number.isNaN(serverTime) ? undefined : serverTime - Date.now();
};

// ---------------------------------------------------------------------------
// Requisição
// ---------------------------------------------------------------------------

export type QueryValue = string | number | boolean | null | undefined;

/** Opções de `apiFetch`. */
export interface ApiFetchOptions {
  method?: "GET" | "POST" | "PUT" | "DELETE";
  /** Objeto serializado como JSON */
  body?: unknown;
  /** Parâmetros de query (nulos/vazios são ignorados) */
  query?: Record<string, QueryValue>;
  /** Envia o Bearer (padrão `true`); 401 só derruba a sessão em chamada autenticada */
  authenticated?: boolean;
  /** `network-first` só vale para GET autenticado */
  cache?: "network-first" | "none";
  /** Permite escrita mesmo com a conectividade marcada offline (ex.: login) */
  allowOffline?: boolean;
  signal?: AbortSignal;
}

/** Resposta com a procedência do dado. */
export interface ApiResponse<T> extends FreshnessInfo {
  data: T;
}

/** Monta `path?query` (sem a base), usado também como chave do cache. */
export const buildPath = (path: string, query?: Record<string, QueryValue>): string => {
  if (!query) return path;
  const params = new URLSearchParams();
  Object.entries(query).forEach(([key, value]) => {
    if (value === null || value === undefined || value === "") return;
    params.append(key, String(value));
  });
  const search = params.toString();
  if (!search) return path;
  return `${path}${path.includes("?") ? "&" : "?"}${search}`;
};

const isAbortError = (err: unknown): boolean => err instanceof DOMException && err.name === "AbortError";

/**
 * `fetch` com timeout combinado ao `signal` do chamador (AbortController + setTimeout, que
 * funciona com timers falsos). Abort do chamador é relançado; rede/timeout viram `null`.
 */
const fetchWithTimeout = async (url: string, init: RequestInit, signal?: AbortSignal): Promise<Response | null> => {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS);
  const abortFromCaller = () => controller.abort();
  if (signal?.aborted) controller.abort();
  else signal?.addEventListener("abort", abortFromCaller, { once: true });

  try {
    return await fetch(url, { ...init, signal: controller.signal });
  } catch (err) {
    if (signal?.aborted && isAbortError(err)) throw err;
    return null;
  } finally {
    clearTimeout(timer);
    signal?.removeEventListener("abort", abortFromCaller);
  }
};

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;

const toFieldErrors = (value: unknown): ApiFieldError[] => {
  if (!Array.isArray(value)) return [];
  return value
    .filter(isRecord)
    .map((item) => ({
      campo: typeof item.campo === "string" ? item.campo : "",
      mensagem: typeof item.mensagem === "string" ? item.mensagem : "",
    }))
    .filter((item) => item.mensagem.length > 0);
};

const toCount = (value: unknown): number => (typeof value === "number" && Number.isFinite(value) ? value : 0);

/** `gap` do envelope (só quando é um objeto). */
const toGap = (value: unknown): DowngradeGap | undefined => {
  if (!isRecord(value)) return undefined;
  return {
    teamsToRemove: toCount(value.teamsToRemove),
    membersToDeactivate: toCount(value.membersToDeactivate),
    seatsInInvitations: toCount(value.seatsInInvitations),
    positionsToRemove: toCount(value.positionsToRemove),
  };
};

/** Inteiro não negativo (ou `undefined`). */
const toNonNegativeInt = (value: unknown): number | undefined =>
  typeof value === "number" && Number.isFinite(value) && value >= 0 ? Math.ceil(value) : undefined;

/** Header `Retry-After` em segundos (a forma de data HTTP não é usada pela API). */
const readRetryAfterHeader = (headers: Headers | null): number | undefined => {
  const raw = headers?.get("Retry-After");
  if (!raw || !/^\d+$/.test(raw.trim())) return undefined;
  return Number(raw.trim());
};

/** Lê o envelope de erro (ou texto puro de 500) e monta o `ApiError`. */
const buildApiError = (status: number, body: string, headers: Headers | null = null): ApiError => {
  const generic = status >= 500 ? i18n.t("erros:servidor") : i18n.t("erros:generico");
  const headerRetry = status === 429 ? readRetryAfterHeader(headers) : undefined;
  const fallback = () => new ApiError(status, generic, [], false, { retryAfterSeconds: headerRetry });
  if (body.trim().length === 0) return fallback();
  try {
    const parsed: unknown = JSON.parse(body);
    if (!isRecord(parsed)) return fallback();
    const erros = toFieldErrors(parsed.erros);
    const mensagem =
      typeof parsed.mensagem === "string" && parsed.mensagem.trim().length > 0
        ? parsed.mensagem
        : (erros[0]?.mensagem ?? generic);
    const codigo = typeof parsed.codigo === "string" && parsed.codigo.length > 0 ? parsed.codigo : undefined;
    return new ApiError(status, mensagem, erros, false, {
      codigo,
      gap: toGap(parsed.gap),
      retryAfterSeconds: toNonNegativeInt(parsed.retryAfterSeconds) ?? headerRetry,
      attemptsLeft: toNonNegativeInt(parsed.attemptsLeft),
      dados: isRecord(parsed.dados) ? parsed.dados : undefined,
    });
  } catch {
    // 500 com `ex.Message` em texto puro (Princípio VII) — não expõe detalhe técnico
    return fallback();
  }
};

const parseSuccessBody = <T>(response: Response, body: string): T => {
  if (response.status === 204 || body.trim().length === 0) return undefined as T;
  try {
    return JSON.parse(body) as T;
  } catch {
    return body as T;
  }
};

/**
 * Chamada à API com a procedência do dado (`stale`/`fetchedAt`). Para a maioria dos usos,
 * prefira `apiFetch`, que devolve só o DTO.
 */
export const apiRequest = async <T>(path: string, options: ApiFetchOptions = {}): Promise<ApiResponse<T>> => {
  const { method = "GET", body, query, authenticated = true, allowOffline = false, signal } = options;
  const fullPath = buildPath(path, query);
  const networkFirst = options.cache === "network-first" && method === "GET" && authenticated;

  if (method !== "GET" && !allowOffline && isOfflineNow()) {
    throw new ApiError(NETWORK_ERROR_STATUS, i18n.t("erros:offlineEscrita"), [], true);
  }

  const userId = networkFirst ? (readStoredSession()?.user.userId ?? null) : null;
  const headers: Record<string, string> = { Accept: "application/json" };
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (authenticated) {
    const token = getStoredToken();
    if (token) headers.Authorization = `Bearer ${token}`;
  }

  const response = await fetchWithTimeout(
    `${API_URL}${fullPath}`,
    { method, headers, body: body === undefined ? undefined : JSON.stringify(body) },
    signal,
  );

  if (response === null) {
    emitNetworkResult({ online: false });
    if (networkFirst && userId !== null) {
      const entry = await offlineCache.get(userId, fullPath);
      if (entry) return { data: entry.data as T, stale: true, fetchedAt: entry.fetchedAt };
      throw new ApiError(NETWORK_ERROR_STATUS, i18n.t("erros:offlineSemDados"), [], true);
    }
    throw new ApiError(NETWORK_ERROR_STATUS, i18n.t("erros:rede"), [], true);
  }

  emitNetworkResult({ online: true, serverOffset: readServerOffset(response) });
  const text = await response.text();

  if (!response.ok) {
    if (response.status === 401 && authenticated) unauthorizedHandler?.();
    const error = buildApiError(response.status, text, response.headers);
    if (authenticated && isEmailNotVerifiedError(error)) emailNotVerifiedHandler?.();
    throw error;
  }

  const data = parseSuccessBody<T>(response, text);
  const fetchedAt = new Date().toISOString();

  // Só grava se a sessão continua a mesma (logout durante a chamada não deixa dado para trás)
  if (networkFirst && userId !== null && data !== undefined && readStoredSession()?.user.userId === userId) {
    void offlineCache.set(userId, fullPath, data);
  }

  return { data, stale: false, fetchedAt };
};

/** Chamada à API que devolve só o DTO (ou `undefined` em 204). */
export const apiFetch = async <T>(path: string, options: ApiFetchOptions = {}): Promise<T> =>
  (await apiRequest<T>(path, options)).data;

/**
 * GET autenticado que devolve o corpo como `Blob` (ex.: PDF do boleto, servido com
 * `Cache-Control: no-store`). Mesmo tratamento de erro do `apiRequest` (401 → sessão encerrada;
 * ≠ 2xx → `ApiError` com `codigo`); nunca passa pelo `offlineCache`.
 */
export const apiFetchBlob = async (path: string, options: Pick<ApiFetchOptions, "query" | "signal"> = {}): Promise<Blob> => {
  const headers: Record<string, string> = { Accept: "application/pdf, application/octet-stream, application/json" };
  const token = getStoredToken();
  if (token) headers.Authorization = `Bearer ${token}`;

  const response = await fetchWithTimeout(
    `${API_URL}${buildPath(path, options.query)}`,
    { method: "GET", headers, cache: "no-store" },
    options.signal,
  );

  if (response === null) {
    emitNetworkResult({ online: false });
    throw new ApiError(NETWORK_ERROR_STATUS, i18n.t("erros:rede"), [], true);
  }

  emitNetworkResult({ online: true, serverOffset: readServerOffset(response) });

  if (!response.ok) {
    if (response.status === 401) unauthorizedHandler?.();
    const error = buildApiError(response.status, await response.text(), response.headers);
    if (isEmailNotVerifiedError(error)) emailNotVerifiedHandler?.();
    throw error;
  }

  return response.blob();
};

/**
 * Confere a conexão com uma chamada leve (`GET /health`, sem Bearer): qualquer resposta HTTP
 * prova que há rede. Atualiza a conectividade como qualquer outra chamada.
 */
export const pingApi = async (): Promise<boolean> => {
  const response = await fetchWithTimeout(`${API_URL}/health`, { method: "GET" });
  if (response === null) {
    emitNetworkResult({ online: false });
    return false;
  }
  emitNetworkResult({ online: true, serverOffset: readServerOffset(response) });
  return true;
};
