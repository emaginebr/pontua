// Primeiro import: registra os textos da contratação (chunk fora do precache) antes do render
import "../i18n/contratacao";
import { useEffect, useId, useRef } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { CircleArrowUp, Hourglass, TriangleAlert } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { cn } from "../utils/cn";
import { notifyInfo } from "../utils/notify";
import { PLAN_ROUTE } from "../utils/plan";
import { clearPlanIntent, contractPathFor } from "../utils/planIntent";
import type { PlanIntentNoticeState } from "../utils/planIntent";
import { Button } from "./Button";
import { buttonClasses } from "./buttonStyles";
import { PLAN_PAY_PARAM } from "./CompanyBlockedBanner";

export interface PlanIntentNoticeProps {
  notice: PlanIntentNoticeState;
  /** Sem conexão: a ação principal fica indisponível ("Dispensar" é local e continua) */
  offline: boolean;
  /** Move o foco para o título ao montar (volta do modal de boas-vindas) */
  autoFocus: boolean;
  /** Chamado depois de mover o foco (consome a flag de navegação) */
  onFocused: () => void;
  className?: string;
}

const ICONS: Record<PlanIntentNoticeState["kind"], LucideIcon> = {
  pending: Hourglass,
  overdue: TriangleAlert,
  deferred: CircleArrowUp,
};

/**
 * Aviso de contratação pendente na Home e em `/empresa` (feature 006, components.md §16.6):
 * pagamento pendente/vencido → "Ver pagamento"; contratação adiada → "Continuar contratação" e
 * "Dispensar". `role="status"` (nunca `alert`). Chunk sob demanda, fora do precache
 * (`PlanIntentNoticeSlot` decide se aparece).
 */
export const PlanIntentNotice = ({ notice, offline, autoFocus, onFocused, className }: PlanIntentNoticeProps) => {
  const { t } = useTranslation();
  const titleId = useId();
  const offlineId = useId();
  const titleRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (!autoFocus) return;
    titleRef.current?.focus();
    onFocused();
  }, [autoFocus, onFocused]);

  const planWithPeriod = t("plano:planWithPeriod", {
    plan: t(`plano:names.${notice.plan}`),
    period: t(`plano:periodsLower.${notice.period}`),
  });
  const deferred = notice.kind === "deferred";
  const Icon = ICONS[notice.kind];

  const target = deferred
    ? contractPathFor({ plan: notice.plan, period: notice.period }, false)
    : `${PLAN_ROUTE}?${PLAN_PAY_PARAM}=1`;
  const actionText = deferred ? t("plano:intent.continue") : t("plano:intent.viewPayment");
  const actionLabel = t(
    deferred ? "plano:intent.continueLabel" : notice.kind === "overdue" ? "plano:intent.viewOverdueLabel" : "plano:intent.viewPendingLabel",
    { planWithPeriod },
  );

  const dismiss = () => {
    clearPlanIntent();
    // Nunca deixa o foco no `body`: vai para o `h1` da tela (mesmo seletor do `useKeepFree`)
    (document.querySelector<HTMLElement>("#conteudo h1") ?? document.querySelector<HTMLElement>("h1"))?.focus();
    notifyInfo(t("plano:intent.dismissed"));
  };

  return (
    <section
      role="status"
      aria-labelledby={titleId}
      // Marca para os irmãos seguintes (ex.: `HomeTabs` anula o `-mt-4` quando vem depois do aviso)
      data-plan-notice=""
      className={cn(
        "mb-4 flex items-start gap-3 rounded-card px-4 py-3.5 text-text lg:items-center",
        deferred ? "bg-primary-soft" : "bg-warning-soft",
        className,
      )}
    >
      <Icon aria-hidden="true" className={cn("mt-0.5 size-6 shrink-0 lg:mt-0", deferred ? "text-primary" : "text-warning")} />
      <div className="flex min-w-0 flex-1 flex-col gap-3 lg:flex-row lg:items-center lg:gap-4">
        <div className="flex min-w-0 flex-1 flex-col gap-1">
          <p id={titleId} ref={titleRef} tabIndex={-1} className="text-body font-bold">
            {t(`plano:intent.${notice.kind}Title`, { planWithPeriod })}
          </p>
          <p className="text-body-sm">{t(`plano:intent.${notice.kind}Text`)}</p>
        </div>
        <div className="flex flex-col gap-1">
          <div className="flex flex-wrap gap-2">
            {offline ? (
              <Button
                size="sm"
                aria-disabled="true"
                aria-label={actionLabel}
                aria-describedby={offlineId}
                className="w-full lg:w-auto"
              >
                {actionText}
              </Button>
            ) : (
              <Link to={target} aria-label={actionLabel} className={buttonClasses({ size: "sm", className: "w-full lg:w-auto" })}>
                {actionText}
              </Link>
            )}
            {deferred && (
              <Button
                variant="tertiary"
                size="sm"
                aria-label={t("plano:intent.dismissLabel", { planWithPeriod })}
                onClick={dismiss}
              >
                {t("plano:intent.dismiss")}
              </Button>
            )}
          </div>
          {offline && (
            <p id={offlineId} className="text-caption text-muted">
              {t("comum:availableOnline")}
            </p>
          )}
        </div>
      </div>
    </section>
  );
};

export default PlanIntentNotice;
