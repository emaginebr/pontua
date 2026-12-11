/**
 * Tipos de cobrança (feature 005, revistos na 008 —
 * specs/008-pagamento-padrao-skill/contracts/api.md › Bloco de pagamento, Cobranças e Cartão salvo).
 * Nada daqui vai para o cache offline. Dados do cartão (`CreditCardInfo`) só existem no estado
 * local do formulário e no corpo da requisição: nunca em Context, storage, URL ou console.
 */
import type { BillingPeriod, PlanCode, PlanOverview } from "./plan";

/** Meio de pagamento (`pix` | `boleto` | `creditCard`). */
export type PaymentMethod = "pix" | "boleto" | "creditCard";

/** Ordem de exibição dos meios (PIX primeiro — o mais rápido). */
export const PAYMENT_METHODS: readonly PaymentMethod[] = ["pix", "boleto", "creditCard"];

/** Origem da cobrança: contratação, troca de plano ou renovação. */
export type PaymentKind = "contract" | "change" | "renewal";

/** Situação da cobrança (`review` = cartão em análise). */
export type PaymentStatus = "pending" | "confirmed" | "overdue" | "canceled" | "refunded" | "declined" | "review";

/** Bandeira e final de um cartão (nunca o número). */
export interface CardInfo {
  /** Bandeira em maiúsculas (ex.: `VISA`) */
  brand: string;
  last4: string;
}

/** Cartão salvo da empresa (`GET saved-card`; só o responsável). */
export interface SavedCardInfo extends CardInfo {
  /** `YYYY-MM-DD` no fuso da empresa */
  savedAt: string;
}

/** Cobrança da empresa (`PaymentInfo`). Valores em centavos. */
export interface PaymentInfo {
  paymentId: number;
  kind: PaymentKind;
  plan: PlanCode;
  billingPeriod: BillingPeriod;
  /** Preço cheio do plano/período */
  listAmountCents: number;
  /** Crédito proporcional do período atual (0 quando não há) */
  prorationCreditCents: number;
  /** Valor cobrado (`listAmountCents − prorationCreditCents`, respeitado o mínimo) */
  amountCents: number;
  method: PaymentMethod;
  /** Cartão usado (só em `creditCard`) */
  card: CardInfo | null;
  paidWithSavedCard: boolean;
  status: PaymentStatus;
  /** `YYYY-MM-DD` no fuso da empresa */
  dueDate: string;
  /** Instante UTC (ISO) da confirmação; nulo enquanto não confirmada */
  confirmedAt: string | null;
  /** `YYYY-MM-DD` no fuso da empresa; nulo enquanto a troca não é confirmada */
  periodStart: string | null;
  periodEnd: string | null;
  /** Texto fixo do Pontua (nunca a mensagem original do provedor) */
  failureReason: string | null;
  /** O responsável pode pagar esta cobrança agora */
  canPay: boolean;
  /** O responsável pode cancelar esta cobrança */
  canCancel: boolean;
}

/** Instruções do PIX: copia e cola, QR e validade. */
export interface PixInstructionsInfo {
  /** PIX Copia e Cola */
  copyPaste: string;
  /** `data:image/png;base64,…` */
  qrCodeImage: string | null;
  /** Validade do QR, horário de Brasília sem fuso (`YYYY-MM-DDTHH:mm:ss`) */
  expiresAt: string | null;
}

/** Instruções do boleto: linha digitável e PDF (rota da própria API, baixada com o token). */
export interface BoletoInstructionsInfo {
  digitableLine: string;
  /** `/api/companies/{companyId}/payments/{paymentId}/boleto.pdf` */
  pdfUrl: string | null;
}

/**
 * `GET payments/{paymentId}`: a cobrança com as instruções. `pix`/`boleto` só vêm para cobranças
 * abertas do meio correspondente.
 */
export interface PaymentDetailInfo extends PaymentInfo {
  pix: PixInstructionsInfo | null;
  boleto: BoletoInstructionsInfo | null;
}

/** Cartão digitado (só em memória até o envio). */
export interface CreditCardInfo {
  /** Nome impresso no cartão (2–100) */
  holderName: string;
  /** 13–19 dígitos */
  number: string;
  /** `01`–`12` */
  expiryMonth: string;
  /** 2 ou 4 dígitos */
  expiryYear: string;
  /** 3–4 dígitos */
  ccv: string;
}

/**
 * Titular do cartão (pode vir pré-preenchido com os dados de cobrança). `name`, `email` e
 * `cpfCnpj` são opcionais: ausentes, o servidor usa os dados de cobrança da empresa (o app só
 * conhece o documento mascarado).
 */
export interface CreditCardHolderInfo {
  name?: string;
  email?: string;
  /** Só dígitos */
  cpfCnpj?: string;
  /** CEP, 8 dígitos */
  postalCode: string;
  /** 1–10 caracteres */
  addressNumber: string;
  /** 10–11 dígitos (DDD + número) */
  phone: string;
}

/**
 * Bloco de pagamento (`PaymentInsertInfo`) de `POST plan/change`, `POST payments/{id}/pay` e
 * `PUT plan/payment-method`:
 * - PIX/boleto: só `method`;
 * - cartão digitado: `creditCard` + `creditCardHolder` (+ `saveCard` opcional);
 * - cartão salvo: `useSavedCard: true`, sem `creditCard`/`creditCardHolder`/`saveCard`.
 */
export interface PaymentInsertInfo {
  method: PaymentMethod;
  /** Salvar o cartão digitado para as próximas compras (desmarcado por padrão) */
  saveCard?: boolean;
  /** Pagar com o cartão salvo da empresa */
  useSavedCard?: boolean;
  creditCard?: CreditCardInfo;
  creditCardHolder?: CreditCardHolderInfo;
}

/** Capacidades de pagamento do ambiente (`PlanOverview.payments`). */
export interface PaymentsCapabilityInfo {
  /** `false` com o pagamento desligado (`paymentMode = disabled`) */
  enabled: boolean;
  methods: PaymentMethod[];
  savedCardEnabled: boolean;
  /** Menor valor cobrável, em centavos */
  minimumChargeCents: number;
}

/**
 * Resultado de um pagamento (`POST payments/{id}/pay` e `POST plan/change` com cobrança):
 * `applied` (cartão aprovado na hora, 200) ou `pending` (PIX/boleto prontos ou cartão em análise,
 * 202).
 */
export interface PaymentCheckoutResult {
  result: "applied" | "pending";
  payment: PaymentDetailInfo;
  overview: PlanOverview;
  /** Só com `saveCard`: `true` salvo, `false` falhou ao salvar; `null` quando não se aplica */
  cardSaved?: boolean | null;
  /** "Cartão salvo para as próximas compras." ou o aviso de falha ao salvar */
  cardSavedMessage?: string | null;
}

/** `DELETE saved-card` (200 mesmo sem cartão). */
export interface SavedCardRemovedInfo {
  mensagem: string;
}

/** Cobrança que ainda pode ser paga (instruções válidas). */
export const isPayableStatus = (status: PaymentStatus): boolean => status === "pending" || status === "overdue";
