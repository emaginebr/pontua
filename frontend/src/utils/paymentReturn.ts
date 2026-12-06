/**
 * Registro de retorno do cartão (docs/design/components.md §18.3): o Asaas devolve o cliente para
 * `/pagamento/retorno` sem nada que identifique a contratação, então o Pontua grava em
 * `localStorage` (não `sessionStorage`: no PWA instalado a volta pode abrir numa aba do navegador)
 * qual cobrança foi aberta, ao confirmar o `CardRedirectModal`. Válido por 2 h; lido e apagado pela
 * página de retorno em qualquer desfecho. Nada sensível: sem dados de cartão.
 */
import type { BillingPeriod, PlanCode } from "../types/plan";

export const PAYMENT_RETURN_STORAGE_KEY = "pontua:paymentReturn";

/** Validade do registro. */
export const PAYMENT_RETURN_TTL_MS = 2 * 60 * 60 * 1000;

/** Onde a contratação começou: passo 5 do assistente ou troca de plano em `/empresa/plano`. */
export type PaymentReturnOrigin = "signup" | "plan";

export interface PaymentReturnRecord {
  paymentId: number;
  companyId: number;
  origin: PaymentReturnOrigin;
  planCode: PlanCode;
  billingPeriod: BillingPeriod;
  /** ISO 8601: momento em que a pessoa saiu para o Asaas */
  createdAt: string;
}

/** `location.state` de `/empresa/plano` vindo da volta do Asaas: foco no título "Seu plano" (§18.5). */
export interface PlanPageFocusState {
  focusMyPlan: true;
}

export const isPlanPageFocusState = (value: unknown): value is PlanPageFocusState =>
  typeof value === "object" && value !== null && (value as Partial<PlanPageFocusState>).focusMyPlan === true;

const PLAN_CODES: readonly PlanCode[] = ["free", "team", "business", "unlimited"];

const storage = (): Storage | null => {
  try {
    return typeof window !== "undefined" ? window.localStorage : null;
  } catch {
    return null;
  }
};

const isPositiveInteger = (value: unknown): value is number =>
  typeof value === "number" && Number.isInteger(value) && value > 0;

/** Valida o objeto lido; `null` quando inválido ou vencido. */
const normalize = (value: unknown, now: number): PaymentReturnRecord | null => {
  if (typeof value !== "object" || value === null) return null;
  const raw = value as Record<string, unknown>;
  if (!isPositiveInteger(raw.paymentId) || !isPositiveInteger(raw.companyId)) return null;
  if (raw.origin !== "signup" && raw.origin !== "plan") return null;
  if (typeof raw.planCode !== "string" || !(PLAN_CODES as readonly string[]).includes(raw.planCode)) return null;
  if (raw.billingPeriod !== "monthly" && raw.billingPeriod !== "yearly") return null;
  if (typeof raw.createdAt !== "string") return null;
  const createdAt = Date.parse(raw.createdAt);
  if (Number.isNaN(createdAt)) return null;
  const age = now - createdAt;
  if (age > PAYMENT_RETURN_TTL_MS || age < -PAYMENT_RETURN_TTL_MS) return null;
  return {
    paymentId: raw.paymentId,
    companyId: raw.companyId,
    origin: raw.origin,
    planCode: raw.planCode as PlanCode,
    billingPeriod: raw.billingPeriod,
    createdAt: raw.createdAt,
  };
};

/** Grava o registro (substitui o anterior). Storage indisponível: a volta cai no estado "sem informação". */
export const savePaymentReturn = (
  record: Omit<PaymentReturnRecord, "createdAt">,
  now: Date = new Date(),
): PaymentReturnRecord => {
  const saved: PaymentReturnRecord = { ...record, createdAt: now.toISOString() };
  try {
    storage()?.setItem(PAYMENT_RETURN_STORAGE_KEY, JSON.stringify(saved));
  } catch {
    // storage cheio ou bloqueado
  }
  return saved;
};

/** Remove o registro. */
export const clearPaymentReturn = (): void => {
  try {
    storage()?.removeItem(PAYMENT_RETURN_STORAGE_KEY);
  } catch {
    // storage indisponível: nada a remover
  }
};

/** Registro válido gravado, ou `null` (o inválido ou vencido é removido). */
export const readPaymentReturn = (now: Date = new Date()): PaymentReturnRecord | null => {
  let text: string | null = null;
  try {
    text = storage()?.getItem(PAYMENT_RETURN_STORAGE_KEY) ?? null;
  } catch {
    return null;
  }
  if (text === null) return null;
  let parsed: unknown = null;
  try {
    parsed = JSON.parse(text);
  } catch {
    parsed = null;
  }
  const record = normalize(parsed, now.getTime());
  if (!record) clearPaymentReturn();
  return record;
};
