// Primeiro import: registra os textos da contratação (chunk fora do precache) antes do render
import "../i18n/contratacao";
import { useId } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ArrowLeftRight, CreditCard } from "lucide-react";
import type { BillingPeriod } from "../types/plan";
import { formatCents, monthlyEquivalentCents } from "../utils/plan";
import type { PaidPlanCode } from "../utils/planIntent";
import { PUBLIC_PLANS } from "../utils/publicPlans";
import { Button } from "./Button";
import { buttonClasses } from "./buttonStyles";

/** Onde o cartão aparece: muda o texto da próxima etapa e as ações (components.md §16.2–§16.4). */
export type ChosenPlanContext = "register" | "login" | "company" | "contract";

export interface ChosenPlanCardProps {
  plan: PaidPlanCode;
  period: BillingPeriod;
  context: ChosenPlanContext;
  /** "Seguir no Grátis" (a página remove a intenção, anuncia e move o foco) */
  onKeepFree?: () => void;
  /** "Trocar plano" (`/?periodo=<p>#planos`); omitido em `company`/`contract` */
  changeHref?: string;
  /** Envio do formulário em andamento: ações `aria-disabled` */
  busy?: boolean;
}

const NEXT_KEY: Record<ChosenPlanContext, string> = {
  // Passo 1 do assistente de cadastro (feature 007, components.md §17.2)
  register: "auth:chosenPlan.nextRegisterWizard",
  login: "auth:chosenPlan.nextLogin",
  company: "empresa:newWithPlan.next",
  contract: "plano:contract.next",
};

/**
 * Plano escolhido na landing (feature 006, components.md §16.2): borda 2 px `primary` (mesma pista
 * de "selecionado" do `PaymentMethodPicker`), nome, periodicidade e preço do catálogo público
 * (`PUBLIC_PLANS`, FR-015), a próxima etapa e as ações "Trocar plano"/"Seguir no Grátis". Em
 * `contract` não há ações. Carregado sob demanda (`LazyChosenPlanCard`).
 */
export const ChosenPlanCard = ({ plan, period, context, onKeepFree, changeHref, busy = false }: ChosenPlanCardProps) => {
  const { t } = useTranslation();
  const titleId = useId();
  const catalog = PUBLIC_PLANS.find((item) => item.code === plan);
  if (!catalog) return null;
  const yearly = period === "yearly";
  const price = formatCents(yearly ? catalog.yearlyCents : catalog.monthlyCents);
  const showChange = changeHref !== undefined && (context === "register" || context === "login");
  const showKeepFree = onKeepFree !== undefined && context !== "contract";

  return (
    <section
      aria-labelledby={titleId}
      className="flex flex-col gap-3 rounded-lg border-2 border-primary bg-surface px-3.5 py-3 text-left"
    >
      <div className="flex items-start gap-3">
        <span className="grid size-10 shrink-0 place-items-center rounded-control bg-primary-soft text-primary">
          <CreditCard aria-hidden="true" className="size-6" />
        </span>
        <div className="flex min-w-0 flex-col">
          <h2 id={titleId} className="text-caption font-[650] text-muted">
            {t("auth:chosenPlan.title")}
          </h2>
          <p className="text-title-sm font-bold text-text">{t(`plano:names.${plan}`)}</p>
          <p className="text-body-sm font-semibold text-text tabular-nums">
            {yearly ? t("auth:chosenPlan.priceYearly", { value: price }) : t("auth:chosenPlan.priceMonthly", { value: price })}
          </p>
          {yearly && (
            <p className="text-caption text-muted tabular-nums">
              {t("auth:chosenPlan.equivalent", { value: formatCents(monthlyEquivalentCents(catalog.yearlyCents)) })}
            </p>
          )}
        </div>
      </div>
      <p className="border-t border-separator pt-2.5 text-caption text-muted">{t(NEXT_KEY[context])}</p>
      {(showChange || showKeepFree) && (
        <div className="-ml-3 flex flex-wrap gap-2">
          {showChange && changeHref && (
            <Link
              to={changeHref}
              aria-label={t("auth:chosenPlan.changeLabel")}
              aria-disabled={busy || undefined}
              onClick={(event) => {
                if (busy) event.preventDefault();
              }}
              className={buttonClasses({ variant: "tertiary", size: "sm" })}
            >
              <ArrowLeftRight aria-hidden="true" className="size-4" />
              {t("auth:chosenPlan.change")}
            </Link>
          )}
          {showKeepFree && (
            <Button
              variant="tertiary"
              size="sm"
              aria-disabled={busy || undefined}
              onClick={() => {
                if (!busy) onKeepFree?.();
              }}
            >
              {t("auth:chosenPlan.keepFree")}
            </Button>
          )}
        </div>
      )}
    </section>
  );
};

export default ChosenPlanCard;
