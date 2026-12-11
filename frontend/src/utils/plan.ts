/**
 * Regras de exibição dos planos (feature 004, docs/design/components.md §13.0): formatação de
 * valores, classificação da troca no cliente (o servidor decide no fim) e diferença do downgrade.
 */
import { paths } from "../routes/paths";
import type { CompanyInfo } from "../types/company";
import type {
  BillingPeriod,
  CompanyPlanSummary,
  DowngradeGap,
  PlanCatalogItem,
  PlanCode,
  PlanUsageInfo,
  SubscriptionInfo,
} from "../types/plan";

/** Rota da página de plano (`/company/plan`). */
export const PLAN_ROUTE = paths.plan();

const BRL = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
const BRL_INTEGER = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL", maximumFractionDigits: 0 });
const PERCENT = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 });

/** Centavos em reais ("R$ 39,90"; zero sai "R$ 0"). O "R$ " usa espaço inseparável. */
export const formatCents = (cents: number): string =>
  cents === 0 ? BRL_INTEGER.format(0) : BRL.format(cents / 100);

/** Desconto ("16,7", "20", "25"). */
export const formatPercent = (value: number): string => PERCENT.format(value);

/** Equivalente mensal do preço anual (`Math.round(yearlyCents / 12)`). */
export const monthlyEquivalentCents = (yearlyCents: number): number => Math.round(yearlyCents / 12);

/** Preço do plano na periodicidade (centavos). */
export const priceCents = (plan: PlanCatalogItem, period: BillingPeriod): number =>
  period === "yearly" ? plan.yearlyCents : plan.monthlyCents;

/** O Grátis não tem periodicidade nem cobrança. */
export const isFreePlan = (plan: Pick<PlanCatalogItem, "code">): boolean => plan.code === "free";

/** Maior desconto anual do catálogo (selo "economize até X%"). */
export const maxDiscountPercent = (plans: PlanCatalogItem[]): number =>
  plans.reduce((max, plan) => Math.max(max, plan.yearlyDiscountPercent), 0);

/** Resumo do plano da empresa (dados offline anteriores à 004 podem não ter `plan`). */
export const planOf = (company: CompanyInfo | null | undefined): CompanyPlanSummary | null => company?.plan ?? null;

/** Empresa bloqueada por falta de pagamento (005; cache antigo sem o campo = não bloqueada). */
export const isCompanyBlocked = (company: CompanyInfo | null | undefined): boolean => planOf(company)?.blocked === true;

/** Vagas livres para convites: limite − membros − vagas reservadas (`null` = ilimitado). */
export const freeSeats = (limit: number | null, usage: PlanUsageInfo): number | null =>
  limit === null ? null : Math.max(0, limit - usage.members - usage.reservedSeats);

/**
 * Classificação da troca pelo par (ordem do plano, periodicidade), igual à tabela de
 * contracts/api.md: `upgrade`/`periodUp` cobram agora; `downgrade`/`periodDown` ficam agendados.
 */
export type PlanChangeDirection = "same" | "upgrade" | "periodUp" | "downgrade" | "periodDown";

export const classifyChange = (
  target: PlanCatalogItem,
  targetPeriod: BillingPeriod | null,
  subscription: SubscriptionInfo,
  catalog: PlanCatalogItem[],
): PlanChangeDirection => {
  const current = catalog.find((plan) => plan.code === subscription.plan);
  const currentOrder = current?.order ?? 0;
  const period = isFreePlan(target) ? null : targetPeriod;
  if (target.order > currentOrder) return "upgrade";
  if (target.order < currentOrder) return "downgrade";
  if (period === subscription.billingPeriod) return "same";
  return period === "yearly" ? "periodUp" : "periodDown";
};

/** A troca agendada leva a este plano e periodicidade. */
export const isScheduledTarget = (
  subscription: SubscriptionInfo,
  plan: PlanCode,
  period: BillingPeriod | null,
): boolean => {
  const scheduled = subscription.scheduledChange;
  if (!scheduled || scheduled.plan !== plan) return false;
  return plan === "free" || scheduled.billingPeriod === period;
};

/** Diferença para caber no destino (data-model.md › DowngradeGap). */
export const downgradeGap = (
  usage: PlanUsageInfo,
  target: Pick<PlanCatalogItem, "maxTeams" | "maxMembers" | "maxPositions">,
): DowngradeGap => {
  const maxPositions = positionsLimitOf(target);
  return {
    teamsToRemove: target.maxTeams === null ? 0 : Math.max(0, usage.teams - target.maxTeams),
    membersToDeactivate:
      target.maxMembers === null ? 0 : Math.max(0, usage.members + usage.reservedSeats - target.maxMembers),
    seatsInInvitations: usage.reservedSeats,
    positionsToRemove: maxPositions === null ? 0 : Math.max(0, (usage.positions ?? 0) - maxPositions),
  };
};

export const isGapBlocking = (gap: DowngradeGap): boolean =>
  gap.teamsToRemove > 0 || gap.membersToDeactivate > 0 || gap.positionsToRemove > 0;

/**
 * Limite de cargos (adendo): `null` = ilimitado **ou** desconhecido (dado anterior ao adendo, sem
 * `maxPositions`) — nos dois casos o cliente não bloqueia e o servidor decide.
 */
export const positionsLimitOf = (limits: { maxPositions?: number | null }): number | null =>
  limits.maxPositions ?? null;

/** O plano traz o limite de cargos (respostas posteriores ao adendo). */
export const hasPositionsLimitInfo = (limits: { maxPositions?: number | null }): boolean =>
  limits.maxPositions !== undefined;

const YMD = /^(\d{4})-(\d{2})-(\d{2})$/;

/**
 * Soma meses a uma data `YYYY-MM-DD` sem fuso (como `DateTime.AddMonths`: o dia é limitado ao
 * último dia do mês de destino — 31/01 + 1 mês = 28/02 ou 29/02).
 */
export const addMonthsYmd = (ymd: string, months: number): string => {
  const match = YMD.exec(ymd);
  if (!match) return ymd;
  const year = Number(match[1]);
  const month = Number(match[2]) - 1 + months;
  const day = Number(match[3]);
  const targetYear = year + Math.floor(month / 12);
  const targetMonth = ((month % 12) + 12) % 12;
  const lastDay = new Date(Date.UTC(targetYear, targetMonth + 1, 0)).getUTCDate();
  const pad = (value: number, size = 2) => String(value).padStart(size, "0");
  return `${pad(targetYear, 4)}-${pad(targetMonth + 1)}-${pad(Math.min(day, lastDay))}`;
};

/** Meses de vigência de uma periodicidade. */
export const periodMonths = (period: BillingPeriod): number => (period === "yearly" ? 12 : 1);
