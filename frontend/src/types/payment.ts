/**
 * Tipos de cobrança (feature 005 — specs/005-pagamento-asaas/contracts/api.md › Cobranças;
 * nomes conferidos em backend/Pontua.DTO/Billing/PaymentInfo.cs e PaymentDetailInfo.cs).
 * Nada daqui vai para o cache offline.
 */
import type { BillingPeriod, PlanCode } from "./plan";

/** Meio de pagamento (`pix` | `boleto` | `creditCard`). */
export type PaymentMethod = "pix" | "boleto" | "creditCard";

/** Ordem de exibição dos meios (PIX primeiro — o mais rápido). */
export const PAYMENT_METHODS: readonly PaymentMethod[] = ["pix", "boleto", "creditCard"];

/** Origem da cobrança: contratação, troca de plano ou renovação. */
export type PaymentKind = "contract" | "change" | "renewal";

/** Situação da cobrança. */
export type PaymentStatus = "pending" | "confirmed" | "overdue" | "canceled" | "refunded" | "declined";

/** Cobrança da empresa (`PaymentInfo`). */
export interface PaymentInfo {
  paymentId: number;
  kind: PaymentKind;
  plan: PlanCode;
  billingPeriod: BillingPeriod;
  amountCents: number;
  method: PaymentMethod;
  status: PaymentStatus;
  /** `YYYY-MM-DD` no fuso da empresa */
  dueDate: string;
  /** Instante UTC (ISO) da confirmação; nulo enquanto não confirmada */
  confirmedAt: string | null;
  /** `YYYY-MM-DD` no fuso da empresa; nulo enquanto a troca não é confirmada */
  periodStart: string | null;
  periodEnd: string | null;
  /** Fatura do Asaas (PIX, boleto e cartão) */
  invoiceUrl: string | null;
  failureReason: string | null;
}

/** Instruções do PIX: copia e cola, QR e validade. */
export interface PixInstructionsInfo {
  /** PIX Copia e Cola */
  payload: string;
  /** `data:image/png;base64,…` */
  qrCodeImage: string | null;
  /** Validade do QR, horário de Brasília sem fuso (`YYYY-MM-DDTHH:mm:ss`) */
  expiresAt: string | null;
}

/** Instruções do boleto: linha digitável e PDF. */
export interface BoletoInstructionsInfo {
  identificationField: string;
  bankSlipUrl: string | null;
}

/**
 * `GET payments/{paymentId}`: a cobrança com as instruções. `pix`/`boleto` só vêm para cobranças
 * `pending`/`overdue` do meio correspondente; cartão usa `invoiceUrl`.
 */
export interface PaymentDetailInfo extends PaymentInfo {
  pix: PixInstructionsInfo | null;
  boleto: BoletoInstructionsInfo | null;
}

/** Cobrança que ainda pode ser paga (instruções válidas). */
export const isPayableStatus = (status: PaymentStatus): boolean => status === "pending" || status === "overdue";
