import { useId } from "react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import "../i18n/plano";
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
import { buttonClasses } from "./buttonStyles";

/** "Seu plano hoje" / "Mudança já agendada" no lugar do botão. */
const STATIC_ACTION = "grid min-h-12 place-items-center text-center text-caption text-muted";

interface PlanCardCommonProps {
  plan: PlanCatalogItem;
  /** Periodicidade escolhida no seletor */
  period: BillingPeriod;
}

/** Cartão do app (`/company/plan`): plano atual, troca agendada e ações do responsável. */
export interface AppPlanCardProps extends PlanCardCommonProps {
  variant?: "app";
  subscription: SubscriptionInfo;
  catalog: PlanCatalogItem[];
  /** Só o responsável vê as ações */
  canManage: boolean;
  /** Sem conexão: ação `aria-disabled` com "Disponível com conexão" */
  offline?: boolean;
  onSelect: (plan: PlanCatalogItem, period: BillingPeriod | null) => void;
  /**
   * Empresa bloqueada (005, components.md §15.9): planos pagos ficam `aria-disabled` apontando
   * para o aviso único acima da grade (id); o Grátis continua habilitado
   */
  lockedReasonId?: string;
  /**
   * Pagamento desligado (008, FR-028): só as trocas que **cobram agora** (upgrade e mensal → anual)
   * ficam `aria-disabled` apontando para o aviso por este id; downgrade (inclusive para plano pago
   * menor), anual → mensal e Grátis continuam (são agendados ou não cobram)
   */
  chargeLockedReasonId?: string;
}

/** Cartão da landing pública (components.md §14.6): sem "Plano atual", CTA é um link. */
export interface PublicPlanCardProps extends PlanCardCommonProps {
  variant: "public";
  /**
   * Destino do CTA ("Contratar" nos pagos, "Criar conta grátis" no Grátis): `signUpPathForPlan`
   * (utils/planIntent) — planos pagos levam `?plan&period` (006, R-01), o Grátis vai a `/signup`
   */
  to: string;
}

export type PlanCardProps = AppPlanCardProps | PublicPlanCardProps;

/** Limites na ordem fixa: colaboradores, equipes, cargos (sem `maxPositions`, a linha não aparece). */
const usePlanLimits = (plan: PlanCatalogItem): Array<{ key: string; icon: LucideIcon; text: string }> => {
  const { t } = useTranslation();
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
  if (plan.maxPositions !== undefined) {
    limits.push(
      plan.maxPositions === null
        ? { key: "positions", icon: InfinityIcon, text: t("plano:card.unlimitedPositions") }
        : { key: "positions", icon: Briefcase, text: t("plano:card.maxPositions", { count: plan.maxPositions }) },
    );
  }
  return limits;
};

/** Selo "economize X%". */
const SaveBadge = ({ percent }: { percent: string }) => {
  const { t } = useTranslation();
  return (
    <span className="inline-flex items-center gap-1 rounded-sm bg-primary-soft px-1.5 py-0.5 text-caption font-bold text-primary">
      <Percent aria-hidden="true" className="size-3.5" />
      {t("plano:card.save", { percent })}
    </span>
  );
};

interface PlanCardBodyProps extends PlanCardCommonProps {
  titleId: string;
  /** Selo ao lado do nome */
  badge?: ReactNode;
  /** Preço por extenso para leitores de tela (o preço visual é `aria-hidden`) */
  priceLabel: string;
  /** Linha abaixo do preço (equivalente mensal, anual, desconto) */
  eq?: ReactNode;
  action?: ReactNode;
  className: string;
}

/** Anatomia comum (components.md §13.7): nome, preço, linha `eq`, limites e ação embaixo. */
const PlanCardBody = ({ plan, period, titleId, badge, priceLabel, eq, action, className }: PlanCardBodyProps) => {
  const { t } = useTranslation();
  const limits = usePlanLimits(plan);
  const free = isFreePlan(plan);
  return (
    <article aria-labelledby={titleId} className={cn("flex h-full flex-col gap-3 rounded-card", className)}>
      <div className="flex flex-wrap items-start justify-between gap-2">
        <h3 id={titleId} className="text-title-sm text-text">
          {plan.name}
        </h3>
        {badge}
      </div>

      <div className="flex flex-col gap-1">
        <p className="sr-only">{priceLabel}</p>
        <p aria-hidden="true" className="flex flex-wrap items-baseline gap-x-1.5">
          <span className="text-title-lg font-[750] whitespace-nowrap text-text tabular-nums">
            {formatCents(free ? 0 : priceCents(plan, period))}
          </span>
          <span className="text-body-sm text-muted">
            {free ? t("plano:card.noCharge") : period === "yearly" ? t("plano:card.perYear") : t("plano:card.perMonth")}
          </span>
        </p>
        {eq && (
          <p aria-hidden="true" className="flex flex-wrap items-center gap-x-2 gap-y-1 text-body-sm text-muted tabular-nums">
            {eq}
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

/**
 * Cartão de plano (components.md §13.7 e §14.6). `variant="app"` (padrão): nome + selo (plano
 * atual ou troca agendada), preço da periodicidade escolhida e a ação certa para o par (plano,
 * periodicidade). `variant="public"`: landing, sem selo de plano atual e com link "Criar conta".
 */
export const PlanCard = (props: PlanCardProps) =>
  props.variant === "public" ? <PublicPlanCard {...props} /> : <AppPlanCard {...props} />;

const AppPlanCard = ({
  plan,
  period,
  subscription,
  catalog,
  canManage,
  offline = false,
  onSelect,
  lockedReasonId,
  chargeLockedReasonId,
}: AppPlanCardProps) => {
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
    // Bloqueio por falta de pagamento: só o Grátis; pagamento desligado: só o que não cobra agora
    const reasonId =
      lockedReasonId !== undefined && !free
        ? lockedReasonId
        : chargeLockedReasonId !== undefined && up
          ? chargeLockedReasonId
          : undefined;
    const locked = reasonId !== undefined;
    const unavailable = offline || locked;
    return (
      <div className="flex flex-col gap-1">
        <Button
          variant={direction === "upgrade" ? "primary" : "secondary"}
          fullWidth
          aria-label={ariaLabel}
          aria-disabled={unavailable || undefined}
          aria-describedby={locked ? reasonId : offline ? offlineId : undefined}
          onClick={() => {
            if (!unavailable) onSelect(plan, targetPeriod);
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

  const badge = isCurrent ? (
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
  );

  const eq =
    !free && period === "yearly" ? (
      <>
        <span>{t("plano:card.equivalent", { value: equivalent })}</span>
        {plan.yearlyDiscountPercent > 0 && <SaveBadge percent={percent} />}
      </>
    ) : undefined;

  return (
    <PlanCardBody
      plan={plan}
      period={period}
      titleId={titleId}
      badge={badge}
      priceLabel={priceLabel}
      eq={eq}
      action={renderAction()}
      className={cn("bg-surface shadow-sm", isCurrent ? "border-2 border-primary p-[15px]" : "border border-separator p-4")}
    />
  );
};

const PublicPlanCard = ({ plan, period, to }: PublicPlanCardProps) => {
  const { t } = useTranslation();
  const titleId = useId();
  const free = isFreePlan(plan);
  const price = formatCents(priceCents(plan, period));
  const yearly = formatCents(plan.yearlyCents);
  const equivalent = formatCents(monthlyEquivalentCents(plan.yearlyCents));
  const percent = formatPercent(plan.yearlyDiscountPercent);
  const hasDiscount = plan.yearlyDiscountPercent > 0;

  // Textos em `landing:planCard.*`: só a landing usa esta variante, e o chunk dela registra o
  // namespace `landing` antes do primeiro render (src/i18n/landing.ts).
  // Linha `eq` sempre presente, para alinhar as alturas dos cartões (§14.6)
  const priceLabel = free
    ? t("landing:planCard.priceFreeLabel", { value: formatCents(0) })
    : period === "yearly"
      ? t("plano:card.priceYearlyLabel", { value: price, equivalent, percent })
      : t("landing:planCard.priceMonthlyLabel", { value: price, yearly, percent });
  const eq = free ? (
    <span>{t("landing:planCard.noExpiry")}</span>
  ) : (
    <>
      <span>
        {period === "yearly"
          ? t("plano:card.equivalent", { value: equivalent })
          : t("landing:planCard.orYearly", { value: yearly })}
      </span>
      {hasDiscount && <SaveBadge percent={percent} />}
    </>
  );

  // Pagos (006, §16.1): "Contratar", com plano e periodicidade no nome acessível (texto visível
  // primeiro, WCAG 2.5.3); o nome muda junto com o seletor, sem anúncio próprio
  const label = free ? t("landing:planCard.signUpFree") : t("landing:planCard.contract");
  const ariaLabel = free
    ? t("landing:planCard.signUpLabel", { label, plan: plan.name })
    : t("landing:planCard.contractLabel", { plan: plan.name, period: t(`plano:periodsLower.${period}`) });
  const action = (
    <Link
      to={to}
      aria-label={ariaLabel}
      className={buttonClasses({ variant: free ? "primary" : "secondary", fullWidth: true })}
    >
      {label}
    </Link>
  );

  return (
    <PlanCardBody
      plan={plan}
      period={period}
      titleId={titleId}
      priceLabel={priceLabel}
      eq={eq}
      action={action}
      className="border border-separator bg-bg p-4 lg:p-5"
    />
  );
};

export default PlanCard;
