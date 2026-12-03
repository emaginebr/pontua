import { useId } from "react";
import { useTranslation } from "react-i18next";
import { Ban, Briefcase, CalendarClock, Check, CircleArrowDown, CircleArrowUp, InfinityIcon, LayoutGrid, Percent, Users } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import type { BillingPeriod, PlanCatalogItem, SubscriptionInfo } from "../types/plan";
import { cn } from "../utils/cn";
import { formatYmdNumeric } from "../utils/dateTime";
import {
  classifyChange,
  formatCents,
  formatPercent,
  isFreePlan,
  isScheduledTarget,
  monthlyEquivalentCents,
  priceCents,
} from "../utils/plan";
import { Button } from "./Button";

/** "Seu plano hoje" / "Mudança já agendada" no lugar do botão. */
const STATIC_ACTION = "grid min-h-12 place-items-center text-center text-caption text-muted";

export interface PlanCardProps {
  plan: PlanCatalogItem;
  /** Periodicidade escolhida no seletor */
  period: BillingPeriod;
  subscription: SubscriptionInfo;
  catalog: PlanCatalogItem[];
  /** Só o responsável vê as ações */
  canManage: boolean;
  /** Sem conexão: ação `aria-disabled` com "Disponível com conexão" */
  offline?: boolean;
  onSelect: (plan: PlanCatalogItem, period: BillingPeriod | null) => void;
}

/**
 * Cartão de plano (components.md §13.7): nome + selo (plano atual ou troca agendada), preço da
 * periodicidade escolhida (anual com o equivalente mensal e o desconto), limites e a ação certa
 * para o par (plano, periodicidade).
 */
export const PlanCard = ({ plan, period, subscription, catalog, canManage, offline = false, onSelect }: PlanCardProps) => {
  const { t } = useTranslation();
  const titleId = useId();
  const offlineId = useId();
  const free = isFreePlan(plan);
  const isCurrent = plan.code === subscription.plan;
  const targetPeriod: BillingPeriod | null = free ? null : period;
  const scheduledHere = isScheduledTarget(subscription, plan.code, targetPeriod);
  const scheduledPlanHere = !isCurrent && subscription.scheduledChange?.plan === plan.code;
  const direction = classifyChange(plan, targetPeriod, subscription, catalog);
  const periodLower = t(`plano:periodsLower.${period}`);

  // --- Preço ---------------------------------------------------------------------------------
  const price = priceCents(plan, period);
  const equivalent = formatCents(monthlyEquivalentCents(plan.yearlyCents));
  const percent = formatPercent(plan.yearlyDiscountPercent);
  const priceLabel = free
    ? t("plano:card.priceFreeLabel", { value: formatCents(0) })
    : period === "yearly"
      ? t("plano:card.priceYearlyLabel", { value: formatCents(price), equivalent, percent })
      : t("plano:card.priceMonthlyLabel", { value: formatCents(price) });

  // --- Limites -------------------------------------------------------------------------------
  const limits: Array<{ key: string; icon: LucideIcon; text: string }> = [
    plan.maxMembers === null
      ? { key: "members", icon: InfinityIcon, text: t("plano:card.unlimitedMembers") }
      : { key: "members", icon: Users, text: t("plano:card.maxMembers", { count: plan.maxMembers }) },
    plan.maxTeams === null
      ? { key: "teams", icon: InfinityIcon, text: t("plano:card.unlimitedTeams") }
      : plan.maxTeams === 0
        ? { key: "teams", icon: Ban, text: t("plano:card.noTeams") }
        : { key: "teams", icon: LayoutGrid, text: t("plano:card.maxTeams", { count: plan.maxTeams }) },
  ];
  // Adendo de cargos (ordem fixa: colaboradores, equipes, cargos); sem o campo, a linha não aparece
  if (plan.maxPositions !== undefined) {
    limits.push(
      plan.maxPositions === null
        ? { key: "positions", icon: InfinityIcon, text: t("plano:card.unlimitedPositions") }
        : { key: "positions", icon: Briefcase, text: t("plano:card.maxPositions", { count: plan.maxPositions }) },
    );
  }

  // --- Ação ----------------------------------------------------------------------------------
  const renderAction = () => {
    if (!canManage) return null;
    // Centralizados e com a altura do botão, para a base dos cartões ficar alinhada (REVIEW T050, A-5)
    if (direction === "same") return <p className={STATIC_ACTION}>{t("plano:card.today")}</p>;
    if (scheduledHere) return <p className={STATIC_ACTION}>{t("plano:card.alreadyScheduled")}</p>;
    const up = direction === "upgrade" || direction === "periodUp";
    const label =
      direction === "upgrade"
        ? t("plano:card.upgrade")
        : direction === "downgrade"
          ? t("plano:card.downgrade", { plan: plan.name })
          : direction === "periodUp"
            ? t("plano:card.toYearly")
            : t("plano:card.toMonthly");
    const ariaLabel =
      direction === "upgrade"
        ? t("plano:card.upgradeLabel", { plan: plan.name, period: periodLower })
        : direction === "downgrade"
          ? free
            ? t("plano:card.downgradeFreeLabel", { plan: plan.name })
            : t("plano:card.downgradeLabel", { plan: plan.name, period: periodLower })
          : direction === "periodUp"
            ? t("plano:card.toYearlyLabel", { plan: plan.name })
            : t("plano:card.toMonthlyLabel", { plan: plan.name });
    const Icon = up ? CircleArrowUp : CircleArrowDown;
    return (
      <div className="flex flex-col gap-1">
        <Button
          variant={direction === "upgrade" ? "primary" : "secondary"}
          fullWidth
          aria-label={ariaLabel}
          aria-disabled={offline || undefined}
          aria-describedby={offline ? offlineId : undefined}
          onClick={() => {
            if (!offline) onSelect(plan, targetPeriod);
          }}
          icon={<Icon aria-hidden="true" className="size-5" />}
        >
          <span className="whitespace-nowrap">{label}</span>
        </Button>
        {offline && (
          <p id={offlineId} className="text-caption text-muted">
            {t("comum:availableOnline")}
          </p>
        )}
      </div>
    );
  };

  const action = renderAction();

  return (
    <article
      aria-labelledby={titleId}
      className={cn(
        "flex h-full flex-col gap-3 rounded-card bg-surface shadow-sm",
        isCurrent ? "border-2 border-primary p-[15px]" : "border border-separator p-4",
      )}
    >
      <div className="flex flex-wrap items-start justify-between gap-2">
        <h3 id={titleId} className="text-title-sm text-text">
          {plan.name}
        </h3>
        {isCurrent ? (
          <span className="inline-flex h-6 items-center gap-1 rounded-sm bg-primary px-2 text-caption font-bold text-on-primary">
            <Check aria-hidden="true" className="size-3.5" />
            {t("plano:card.current")}
          </span>
        ) : (
          scheduledPlanHere &&
          subscription.scheduledChange && (
            <span className="inline-flex h-6 items-center gap-1 rounded-sm bg-warning-soft px-2 text-caption font-bold text-warning">
              <CalendarClock aria-hidden="true" className="size-3.5" />
              {t("plano:card.scheduled", { date: formatYmdNumeric(subscription.scheduledChange.effectiveAt) })}
            </span>
          )
        )}
      </div>

      <div className="flex flex-col gap-1">
        <p className="sr-only">{priceLabel}</p>
        <p aria-hidden="true" className="flex flex-wrap items-baseline gap-x-1.5">
          <span className="text-title-lg font-[750] whitespace-nowrap text-text tabular-nums">{formatCents(free ? 0 : price)}</span>
          <span className="text-body-sm text-muted">
            {free ? t("plano:card.noCharge") : period === "yearly" ? t("plano:card.perYear") : t("plano:card.perMonth")}
          </span>
        </p>
        {!free && period === "yearly" && (
          <p aria-hidden="true" className="flex flex-wrap items-center gap-x-2 gap-y-1 text-body-sm text-muted tabular-nums">
            <span>{t("plano:card.equivalent", { value: equivalent })}</span>
            {plan.yearlyDiscountPercent > 0 && (
              <span className="inline-flex items-center gap-1 rounded-sm bg-primary-soft px-1.5 py-0.5 text-caption font-bold text-primary">
                <Percent aria-hidden="true" className="size-3.5" />
                {t("plano:card.save", { percent })}
              </span>
            )}
          </p>
        )}
      </div>

      <ul aria-label={t("plano:card.limitsLabel", { plan: plan.name })} className="flex flex-col gap-1.5">
        {limits.map(({ key, icon: Icon, text }) => (
          <li key={key} className="flex items-center gap-2 text-body-sm text-text">
            <Icon aria-hidden="true" className="size-4 shrink-0 text-muted" />
            {text}
          </li>
        ))}
      </ul>

      {action && <div className="mt-auto pt-1">{action}</div>}
    </article>
  );
};

export default PlanCard;
