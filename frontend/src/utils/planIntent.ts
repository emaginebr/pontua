/**
 * Intenção de compra (feature 006 — specs/006-cadastro-plano-pago/data-model.md, R-01/R-02):
 * plano pago escolhido na landing, guardado em `localStorage` até ser contratado, dispensado ou
 * expirar (24 h enquanto não houver empresa vinculada). Leitura tolerante: JSON inválido, plano
 * `free`/desconhecido ou intenção expirada são removidos e tratados como inexistentes.
 */
import type { CompanyInfo } from "../types/company";
import type { BillingPeriod, CompanyPlanSummary, PlanCode } from "../types/plan";

export const PLAN_INTENT_STORAGE_KEY = "pontua:planIntent";

/** Evento local disparado em `window` a cada gravação (o `storage` só chega às outras abas). */
export const PLAN_INTENT_EVENT = "pontua:planIntent";

/** Validade da intenção sem `companyId`. */
export const PLAN_INTENT_TTL_MS = 24 * 60 * 60 * 1000;

/** Parâmetros de query da landing/cadastro (`?plano=<code>&periodo=<mensal|anual>`). */
export const PLAN_PARAM = "plano";
export const PLAN_PERIOD_PARAM = "periodo";

/** Valores de `periodo` na URL — os mesmos de `PERIOD_VALUES` da `PlanPage`. */
export const PLAN_PERIOD_VALUES: Record<BillingPeriod, string> = { monthly: "mensal", yearly: "anual" };

/** Planos que podem ser intenção de compra (o Grátis não é). */
export type PaidPlanCode = Exclude<PlanCode, "free">;

const PAID_PLANS: readonly PaidPlanCode[] = ["team", "business", "unlimited"];

export interface PlanChoice {
  plan: PaidPlanCode;
  period: BillingPeriod;
}

export interface PlanIntent extends PlanChoice {
  /** ISO 8601: momento da escolha */
  createdAt: string;
  /** Empresa criada/escolhida para a contratação */
  companyId?: number;
  /** ISO 8601: quando a pessoa escolheu "Pagar depois" / fechou o modal sem cobrança */
  deferredAt?: string;
}

export const isPaidPlanCode = (value: unknown): value is PaidPlanCode =>
  typeof value === "string" && (PAID_PLANS as readonly string[]).includes(value);

const isBillingPeriod = (value: unknown): value is BillingPeriod => value === "monthly" || value === "yearly";

const isValidDate = (value: unknown): value is string =>
  typeof value === "string" && !Number.isNaN(Date.parse(value));

const storage = (): Storage | null => {
  try {
    return typeof window !== "undefined" ? window.localStorage : null;
  } catch {
    return null;
  }
};

const notify = () => {
  if (typeof window !== "undefined") window.dispatchEvent(new Event(PLAN_INTENT_EVENT));
};

const remove = (): void => {
  try {
    storage()?.removeItem(PLAN_INTENT_STORAGE_KEY);
  } catch {
    // storage indisponível: nada a remover
  }
};

const write = (intent: PlanIntent): void => {
  try {
    storage()?.setItem(PLAN_INTENT_STORAGE_KEY, JSON.stringify(intent));
  } catch {
    // storage cheio ou bloqueado: a intenção só não persiste
  }
  notify();
};

/** Valida o objeto lido; `null` quando não é uma intenção utilizável. */
const normalize = (value: unknown, now: number): PlanIntent | null => {
  if (typeof value !== "object" || value === null) return null;
  const raw = value as Record<string, unknown>;
  if (!isPaidPlanCode(raw.plan) || !isValidDate(raw.createdAt)) return null;
  const companyId = typeof raw.companyId === "number" && Number.isInteger(raw.companyId) && raw.companyId > 0
    ? raw.companyId
    : undefined;
  if (companyId === undefined && now - Date.parse(raw.createdAt) > PLAN_INTENT_TTL_MS) return null;
  const intent: PlanIntent = {
    plan: raw.plan,
    period: isBillingPeriod(raw.period) ? raw.period : "monthly",
    createdAt: raw.createdAt,
  };
  if (companyId !== undefined) intent.companyId = companyId;
  if (isValidDate(raw.deferredAt)) intent.deferredAt = raw.deferredAt;
  return intent;
};

/** Intenção válida gravada, ou `null`. Remove do storage o que for inválido ou expirado. */
export const readPlanIntent = (now: Date = new Date()): PlanIntent | null => {
  let text: string | null = null;
  try {
    text = storage()?.getItem(PLAN_INTENT_STORAGE_KEY) ?? null;
  } catch {
    return null;
  }
  if (text === null) return null;
  let parsed: unknown;
  try {
    parsed = JSON.parse(text);
  } catch {
    parsed = null;
  }
  const intent = normalize(parsed, now.getTime());
  if (!intent) remove();
  return intent;
};

/** Grava uma nova intenção (substitui a anterior, sem empresa nem adiamento). */
export const savePlanIntent = ({ plan, period }: PlanChoice, now: Date = new Date()): PlanIntent => {
  const intent: PlanIntent = { plan, period, createdAt: now.toISOString() };
  write(intent);
  return intent;
};

/** Vincula a intenção atual à empresa da contratação (deixa de expirar). Sem intenção: `null`. */
export const attachCompany = (companyId: number): PlanIntent | null => {
  const current = readPlanIntent();
  if (!current) return null;
  const intent: PlanIntent = { ...current, companyId };
  write(intent);
  return intent;
};

/** Marca a intenção como adiada ("Pagar depois"). Sem intenção: `null`. */
export const markDeferred = (now: Date = new Date()): PlanIntent | null => {
  const current = readPlanIntent(now);
  if (!current) return null;
  const intent: PlanIntent = { ...current, deferredAt: now.toISOString() };
  write(intent);
  return intent;
};

/** Remove a intenção (contratada, dispensada, convite, "Seguir no Grátis"). */
export const clearPlanIntent = (): void => {
  remove();
  notify();
};

/**
 * Lê `?plano&periodo`: só `team|business|unlimited` (outro valor = `null`); `periodo` aceita
 * `mensal|anual` e, ausente ou inválido, vale mensal.
 */
export const parsePlanParams = (searchParams: URLSearchParams): PlanChoice | null => {
  const plan = searchParams.get(PLAN_PARAM);
  if (!isPaidPlanCode(plan)) return null;
  const period: BillingPeriod = searchParams.get(PLAN_PERIOD_PARAM) === PLAN_PERIOD_VALUES.yearly ? "yearly" : "monthly";
  return { plan, period };
};

/** Query `plano=<code>&periodo=<mensal|anual>` de uma escolha. */
export const planChoiceSearch = ({ plan, period }: PlanChoice): string =>
  new URLSearchParams({ [PLAN_PARAM]: plan, [PLAN_PERIOD_PARAM]: PLAN_PERIOD_VALUES[period] }).toString();

/** Destino do CTA de um plano na landing: pagos levam a escolha; o Grátis vai a `/cadastro`. */
export const signUpPathForPlan = (plan: PlanCode, period: BillingPeriod, base = "/cadastro"): string =>
  isPaidPlanCode(plan) ? `${base}?${planChoiceSearch({ plan, period })}` : base;

/** Rota que resolve para onde a contratação segue depois de entrar (R-03). */
export const CONTRACT_ROUTE = "/contratar";

/** Parâmetros da `PlanPage` que abrem a contratação (`?contratar=<code>&periodo=<p>&origem=cadastro`). */
export const CONTRACT_PARAM = "contratar";
export const ORIGIN_PARAM = "origem";
export const ORIGIN_SIGNUP = "cadastro";

/** `/empresa/plano?contratar=<code>&periodo=<p>[&origem=cadastro]` (R-04). */
export const contractPathFor = ({ plan, period }: PlanChoice, fromSignUp = true): string => {
  const params = new URLSearchParams({ [CONTRACT_PARAM]: plan, [PLAN_PERIOD_PARAM]: PLAN_PERIOD_VALUES[period] });
  if (fromSignUp) params.set(ORIGIN_PARAM, ORIGIN_SIGNUP);
  return `/empresa/plano?${params.toString()}`;
};

/**
 * A intenção ainda conduz a navegação (login, `/bem-vindo`): existe e não foi adiada. Adiada, quem
 * traz a pessoa de volta é o aviso na tela inicial (R-05).
 */
export const isLeadingIntent = (intent: PlanIntent | null): intent is PlanIntent =>
  intent !== null && intent.deferredAt === undefined;

/** Ordem do catálogo (0 = Grátis). */
const PLAN_RANK: Record<PlanCode, number> = { free: 0, team: 1, business: 2, unlimited: 3 };

/**
 * O plano vigente já atende a escolha: o mesmo plano ou um maior. Compara **só o plano**, como a
 * `PlanPage` (FR-012, R-04): o mesmo plano em outra periodicidade já está contratado — trocar a
 * periodicidade é a da 005 (Empresa › Plano), não uma contratação nova.
 */
export const planCoversChoice = (
  current: Pick<CompanyPlanSummary, "code">,
  choice: Pick<PlanChoice, "plan">,
): boolean => PLAN_RANK[current.code] >= PLAN_RANK[choice.plan];

/** Variante do `PlanIntentNotice` (components.md §16.6). */
export type PlanIntentNoticeState =
  | { kind: "pending" | "overdue"; plan: PlanCode; period: BillingPeriod }
  | { kind: "deferred"; plan: PaidPlanCode; period: BillingPeriod };

export interface PlanIntentNoticeResolution {
  notice: PlanIntentNoticeState | null;
  /** A intenção desta empresa já foi atendida pelo plano vigente: deve ser removida */
  clearIntent: boolean;
}

/**
 * Prioridade do aviso (§16.6), sem chamada extra: só o responsável; empresa bloqueada → nada (o
 * `CompanyBlockedBanner` ocupa o lugar); cobrança `pending`/`overdue` → aviso de pagamento;
 * intenção adiada desta empresa → "Continue a contratação"; plano vigente ≥ intenção → remove.
 */
export const resolvePlanIntentNotice = (
  company: CompanyInfo | null | undefined,
  intent: PlanIntent | null,
): PlanIntentNoticeResolution => {
  const plan = company?.plan;
  if (!company || !plan || !company.myAccess.isOwner || plan.blocked === true) {
    return { notice: null, clearIntent: false };
  }
  const ownIntent = intent !== null && intent.companyId === company.companyId ? intent : null;
  const covered = ownIntent !== null && planCoversChoice(plan, ownIntent);
  const pending = plan.pendingPayment ?? null;
  if (pending) {
    return { notice: { kind: pending.status, plan: pending.plan, period: pending.billingPeriod }, clearIntent: covered };
  }
  if (covered) return { notice: null, clearIntent: true };
  if (ownIntent?.deferredAt !== undefined) {
    return { notice: { kind: "deferred", plan: ownIntent.plan, period: ownIntent.period }, clearIntent: false };
  }
  return { notice: null, clearIntent: false };
};
