/**
 * Tipos de planos de assinatura (feature 004 — specs/004-planos-assinatura/contracts/api.md;
 * deltas da 005 — specs/005-pagamento-asaas/contracts/api.md › Plano).
 */
import type { PaymentInfo, PaymentMethod } from "./payment";

/** Código do plano, na ordem do catálogo. */
export type PlanCode = "free" | "team" | "business" | "unlimited";

/** Periodicidade da cobrança (o Grátis não tem: `null`). */
export type BillingPeriod = "monthly" | "yearly";

/**
 * Provedor de pagamento (005, FR-021): `simulated` (dev/testes), `sandbox` (Asaas, ambiente de
 * testes) ou `production` (Asaas real).
 */
export type PaymentMode = "simulated" | "sandbox" | "production";

/** Bloqueio por falta de pagamento (005, R-06). */
export interface BlockedInfo {
  /** `YYYY-MM-DD` no fuso da empresa */
  since: string;
  /** Cobrança que causou o bloqueio */
  paymentId: number | null;
}

/** Limites de um plano; `null` = ilimitado. */
export interface PlanLimits {
  maxTeams: number | null;
  maxMembers: number | null;
  /**
   * Cargos ativos (adendo de cargos). Opcional no tipo: o cache offline gravado antes do campo
   * existir não o traz — ausência = sem bloqueio no cliente (o servidor decide).
   */
  maxPositions?: number | null;
}

/** Uso atual da empresa. */
export interface PlanUsageInfo {
  /** Membros ativos */
  members: number;
  /** Vagas reservadas em convites pendentes */
  reservedSeats: number;
  /** Equipes ativas */
  teams: number;
  /** Cargos ativos — arquivados não contam (adendo; opcional pelo mesmo motivo de `maxPositions`) */
  positions?: number;
}

/** Plano do catálogo com limites e preços (centavos). */
export interface PlanCatalogItem {
  code: PlanCode;
  name: string;
  /** Posição no catálogo (0 = Grátis); maior = plano maior */
  order: number;
  maxTeams: number | null;
  maxMembers: number | null;
  /** Cargos ativos: 3, 10, 25 ou `null` (ilimitado). Ausente em respostas anteriores ao adendo */
  maxPositions?: number | null;
  monthlyCents: number;
  yearlyCents: number;
  /** Desconto do anual sobre 12 mensais (0, 16.7, 20, 25) */
  yearlyDiscountPercent: number;
}

/** Troca agendada para o fim do período (downgrade ou anual → mensal). */
export interface ScheduledChangeInfo {
  plan: PlanCode;
  billingPeriod: BillingPeriod | null;
  /** `YYYY-MM-DD` no fuso da empresa */
  effectiveAt: string;
}

/** Assinatura vigente. Datas `YYYY-MM-DD` no fuso da empresa. */
export interface SubscriptionInfo {
  plan: PlanCode;
  billingPeriod: BillingPeriod | null;
  currentPeriodStart: string;
  /** Nulo no Grátis */
  currentPeriodEnd: string | null;
  /** Meio das renovações (005); nulo no Grátis ou sem assinatura no provedor */
  paymentMethod: PaymentMethod | null;
  /**
   * Plano pago sem assinatura no Asaas (herdado do simulado da 004, R-10) a menos de 7 dias do fim
   * ou vencido: o responsável paga a renovação com `POST plan/change` no plano e periodicidade
   * atuais (responde `202 pending` com `payment.kind = "renewal"`)
   */
  renewalPaymentRequired: boolean;
  /** Bloqueio por falta de pagamento (005); nulo quando não bloqueada */
  blocked: BlockedInfo | null;
  scheduledChange: ScheduledChangeInfo | null;
}

/** `GET /api/companies/{id}/plan` */
export interface PlanOverview {
  paymentMode: PaymentMode;
  plans: PlanCatalogItem[];
  subscription: SubscriptionInfo;
  usage: PlanUsageInfo;
  /** Limites efetivos (mínimo com o agendado) */
  limits: PlanLimits;
  /** Uso acima dos limites do plano atual */
  overLimit: boolean;
  /** `true` só para o responsável */
  canManage: boolean;
  /**
   * Tentativa de troca ou renovação pendente/vencida (005); só para o responsável (nulo para os
   * demais). A leitura reconcilia com o provedor.
   */
  pendingPayment: PaymentInfo | null;
  /** A empresa já tem dados de cobrança (005); só para o responsável (falso para os demais) */
  billingProfileComplete: boolean;
}

/** Resumo do plano em `CompanyInfo.plan` (todos os membros). */
export interface CompanyPlanSummary {
  code: PlanCode;
  name: string;
  /**
   * Periodicidade vigente (`null` no Grátis). Opcional no tipo: o cache offline gravado antes do
   * campo existir não o traz — ausência = sem periodicidade.
   */
  billingPeriod?: BillingPeriod | null;
  /** Limites efetivos */
  limits: PlanLimits;
  usage: PlanUsageInfo;
  overLimit: boolean;
  /**
   * Empresa bloqueada por falta de pagamento (005), para todos os membros. Opcional no tipo: o
   * cache offline gravado antes do campo existir não o traz — ausência = não bloqueada.
   */
  blocked?: boolean;
  scheduledChange: ScheduledChangeInfo | null;
  /**
   * Cobrança de contratação/troca `pending`/`overdue` (006, R-06): só para o responsável; `null`
   * para os demais e para renovação. Opcional no tipo pelo mesmo motivo de `blocked` (cache
   * offline anterior ao campo) — ausência = sem pendência.
   */
  pendingPayment?: CompanyPendingPayment | null;
}

/** Resumo da cobrança pendente em `CompanyPlanSummary.pendingPayment` (006). */
export interface CompanyPendingPayment {
  plan: PlanCode;
  billingPeriod: BillingPeriod;
  status: "pending" | "overdue";
}

/** `POST /api/companies/{id}/plan/change` (`billingPeriod` nulo só para `free`). */
export interface PlanChangeInsertInfo {
  plan: PlanCode;
  billingPeriod: BillingPeriod | null;
  /**
   * Obrigatório na troca imediata com o provedor real (contratação, upgrade, mensal → anual);
   * ignorado no agendamento e no Grátis; no simulado, o servidor usa PIX
   */
  paymentMethod?: PaymentMethod;
}

/**
 * `PUT /api/companies/{id}/plan/payment-method` (005, só o responsável; permitido no bloqueio):
 * meio das próximas renovações (e da renovação pendente/vencida). 204; 422 no Grátis ("O plano
 * Grátis não tem cobrança."); 400 no campo `paymentMethod`.
 */
export interface PaymentMethodInsertInfo {
  paymentMethod: PaymentMethod;
}

/**
 * Resposta da troca: `applied` (vale já, 200), `scheduled` (fim do período, 200) ou `pending`
 * (005, 202: aguardando o pagamento de `payment`).
 */
export interface PlanChangeResult {
  result: "applied" | "scheduled" | "pending";
  /** Só em `pending` */
  payment?: PaymentInfo;
  overview: PlanOverview;
}

export type PlanChangeKind =
  | "initial"
  | "upgrade"
  | "periodChange"
  | "downgradeScheduled"
  | "downgradeCanceled"
  | "downgradeApplied"
  | "renewal";

export type PaymentResult = "approved" | "declined" | "notApplicable";

/** Registro do histórico de trocas (`GET plan/history`, só o responsável). */
export interface PlanChangeInfo {
  kind: PlanChangeKind;
  fromPlan: PlanCode | null;
  fromBillingPeriod: BillingPeriod | null;
  toPlan: PlanCode;
  toBillingPeriod: BillingPeriod | null;
  amountCents: number;
  paymentResult: PaymentResult;
  /** Nome de quem trocou; nulo nas automáticas */
  changedBy: string | null;
  /** ISO UTC */
  createdAt: string;
  /**
   * `YYYY-MM-DD` no fuso da empresa: data em que a troca vale. Só em `downgradeScheduled`; nulo
   * (ou ausente) nos demais
   */
  effectiveAt?: string | null;
}

/** Diferença que impede o downgrade (`gap` do 422 `plan_downgrade_blocked`). */
export interface DowngradeGap {
  teamsToRemove: number;
  membersToDeactivate: number;
  seatsInInvitations: number;
  /** Cargos a excluir ou arquivar (adendo de cargos) */
  positionsToRemove: number;
}

/** Códigos de erro de plano no envelope (`codigo`). */
export type PlanErrorCode =
  | "plan_limit_teams"
  | "plan_limit_members"
  | "plan_limit_positions"
  | "plan_downgrade_blocked"
  | "payment_declined"
  | "company_blocked"
  | "billing_profile_required"
  | "payment_gateway_unavailable";

/** Códigos de recusa por limite (mostrados com `PlanLimitError`). */
export type PlanLimitCode = "plan_limit_teams" | "plan_limit_members" | "plan_limit_positions";
