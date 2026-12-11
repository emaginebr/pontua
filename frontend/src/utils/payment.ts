import type { PaymentDetailInfo, PaymentInfo } from "../types/payment";
import type { PlanOverview } from "../types/plan";

/** A cobrança não pode mais ser paga (troca vencida/cancelada; qualquer uma recusada/estornada). */
export const isInvalidPayment = (payment: PaymentInfo): boolean =>
  payment.status === "canceled" ||
  payment.status === "declined" ||
  payment.status === "refunded" ||
  (payment.status === "overdue" && payment.kind !== "renewal");

/** Cobrança a exibir: a última leitura ou, no cartão, a resposta da geração (sem PIX/boleto). */
export const shownPaymentOf = (
  detail: PaymentDetailInfo | null,
  payment: PaymentInfo | null,
): PaymentDetailInfo | null =>
  detail ?? (payment && payment.method === "creditCard" ? { ...payment, pix: null, boleto: null } : null);

/**
 * Pagamento desligado no ambiente (`paymentMode = disabled` ou `payments.enabled = false`, 008
 * FR-028): só o que **cobra** fica indisponível — contratação, upgrade, mensal → anual, pagar
 * cobrança e trocar o cartão. Downgrade agendado, cancelar agendamento, ir para o Grátis, cancelar
 * cobrança e consultas continuam.
 */
export const isPaymentOff = (overview: Pick<PlanOverview, "paymentMode" | "payments">): boolean =>
  overview.paymentMode === "disabled" || !overview.payments.enabled;

/** Tentativa de troca vencida (não pede ação: gera-se outra) — "Expirada", não "Vencida" (§19.11.1). */
export const isExpiredAttempt = (payment: Pick<PaymentInfo, "status" | "kind">): boolean =>
  payment.status === "overdue" && payment.kind !== "renewal";
