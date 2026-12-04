import type { PaymentDetailInfo, PaymentInfo } from "../types/payment";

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
