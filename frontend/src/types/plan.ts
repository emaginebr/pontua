/** Tipos de planos de assinatura (feature 004 — specs/004-planos-assinatura/contracts/api.md). */

/** Código do plano, na ordem do catálogo. */
export type PlanCode = "free" | "team" | "business" | "unlimited";

/** Periodicidade da cobrança (o Grátis não tem: `null`). */
export type BillingPeriod = "monthly" | "yearly";

/** Modo do gateway de pagamento (só existe o simulado nesta versão — FR-023). */
export type PaymentMode = "simulated";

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
  scheduledChange: ScheduledChangeInfo | null;
}

/** `POST /api/companies/{id}/plan/change` (`billingPeriod` nulo só para `free`). */
export interface PlanChangeInsertInfo {
  plan: PlanCode;
  billingPeriod: BillingPeriod | null;
}

/** Resposta da troca: aplicada agora ou agendada para o fim do período. */
export interface PlanChangeResult {
  result: "applied" | "scheduled";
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
  | "payment_declined";

/** Códigos de recusa por limite (mostrados com `PlanLimitError`). */
export type PlanLimitCode = "plan_limit_teams" | "plan_limit_members" | "plan_limit_positions";
