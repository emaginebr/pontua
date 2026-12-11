import { useEffect, useMemo, useState } from "react";
import type { FormEvent } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Check } from "lucide-react";
import "../../i18n/cadastro";
import "../../i18n/plano";
import { BillingPeriodToggle } from "../../components/BillingPeriodToggle";
import { Button } from "../../components/Button";
import { ErrorState } from "../../components/ErrorState";
import { LoadingState } from "../../components/LoadingState";
import { PageHeader } from "../../components/PageHeader";
import { usePlan } from "../../hooks/usePlan";
import type { BillingPeriod, PlanCatalogItem, PlanCode } from "../../types/plan";
import { cn } from "../../utils/cn";
import { formatCents, isFreePlan, maxDiscountPercent, monthlyEquivalentCents } from "../../utils/plan";
import { parsePlanParams, planChoiceQuery, readPlanIntent } from "../../utils/planIntent";
import { paths } from "../../routes/paths";
import { PUBLIC_PLANS } from "../../utils/publicPlans";
import { SignupLayout } from "./SignupLayout";
import { useSignupCompany } from "./useSignupCompany";
import type { DoneStepState } from "./useSignupCompany";

interface Choice {
  plan: PlanCode;
  period: BillingPeriod;
}

/**
 * Pré-seleção (components.md §17.5): a escolha que voltou do passo 5 ("Trocar plano",
 * `?plan&period`) → a intenção da landing (006) → Grátis mensal.
 */
const initialChoice = (searchParams: URLSearchParams): Choice => {
  const fromUrl = parsePlanParams(searchParams);
  if (fromUrl) return fromUrl;
  const intent = readPlanIntent();
  if (intent) return { plan: intent.plan, period: intent.period };
  return { plan: "free", period: "monthly" };
};

/**
 * Passo 4 do assistente (`/signup/plan`, components.md §17.5): seletor Mensal/Anual e os planos
 * como cartões de rádio (um grupo nativo, setas trocam a escolha). Grátis não chama a API (a
 * empresa já nasce no Grátis) e vai direto à conclusão, com o passo 5 "Não se aplica" na hora;
 * pago segue para o pagamento (`/signup/payment?plan&period`).
 */
const StepPlan = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const { company, loading, error, retry } = useSignupCompany();
  const { overview, loadOverview } = usePlan();
  const [choice, setChoice] = useState<Choice>(() => initialChoice(searchParams));
  const companyId = company?.companyId ?? null;

  // O passo 5 usa o mesmo `overview` (dados de cobrança, ambiente): já carrega aqui
  useEffect(() => {
    if (companyId !== null && overview === null) void loadOverview();
  }, [companyId, overview, loadOverview]);

  // Catálogo do servidor; enquanto não chega, o público (mesmos valores — feature 004)
  const plans = useMemo<PlanCatalogItem[]>(
    () => overview?.plans ?? PUBLIC_PLANS.map((plan) => ({ ...plan, name: t(`plano:names.${plan.code}`) })),
    [overview, t],
  );

  const free = choice.plan === "free";

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (choice.plan === "free") {
      const state: DoneStepState = { payment: "free", plan: "free", period: null };
      navigate(paths.signupDone(), { state });
      return;
    }
    navigate(paths.signupPayment(planChoiceQuery({ plan: choice.plan, period: choice.period })));
  };

  const limitsOf = (plan: PlanCatalogItem): string => {
    const parts = [
      plan.maxMembers === null
        ? t("plano:card.unlimitedMembers")
        : t("plano:card.maxMembers", { count: plan.maxMembers }),
      plan.maxTeams === null
        ? t("plano:card.unlimitedTeams")
        : plan.maxTeams === 0
          ? t("plano:card.noTeams")
          : t("plano:card.maxTeams", { count: plan.maxTeams }),
    ];
    if (plan.maxPositions !== undefined) {
      parts.push(
        plan.maxPositions === null
          ? t("plano:card.unlimitedPositions")
          : t("plano:card.maxPositions", { count: plan.maxPositions }),
      );
    }
    return parts.join(" · ");
  };

  const priceOf = (plan: PlanCatalogItem): string => {
    if (isFreePlan(plan)) return t("cadastro:plan.free");
    return choice.period === "yearly"
      ? `${formatCents(plan.yearlyCents)}${t("plano:card.perYear")}`
      : `${formatCents(plan.monthlyCents)}${t("plano:card.perMonth")}`;
  };

  return (
    <SignupLayout step={4} skipPayment={free} wide top>
      <PageHeader title={t("cadastro:plan.title")} subtitle={t("cadastro:plan.lead")} className="mb-0" />

      {loading ? (
        <LoadingState lines={4} />
      ) : error !== null ? (
        <ErrorState message={error || null} onRetry={retry} />
      ) : (
        <form noValidate onSubmit={handleSubmit} className="flex flex-col gap-4">
          <BillingPeriodToggle
            value={choice.period}
            onChange={(period) => setChoice((current) => ({ ...current, period }))}
            maxDiscountPercent={maxDiscountPercent(plans)}
          />
          <fieldset className="grid gap-3 lg:grid-cols-2">
            <legend className="sr-only">{t("cadastro:plan.legend")}</legend>
            {plans.map((plan) => {
              const checked = plan.code === choice.plan;
              const yearlyPaid = !isFreePlan(plan) && choice.period === "yearly";
              return (
                <label
                  key={plan.code}
                  className={cn(
                    "grid min-h-[88px] cursor-pointer grid-cols-[24px_1fr] gap-3 rounded-lg has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-focus",
                    checked
                      ? "border-2 border-primary bg-primary-soft px-[15px] py-[13px]"
                      : "border border-separator bg-surface px-4 py-3.5",
                  )}
                >
                  <input
                    type="radio"
                    name="plan"
                    value={plan.code}
                    checked={checked}
                    onChange={() => setChoice((current) => ({ ...current, plan: plan.code }))}
                    className="sr-only"
                  />
                  <span
                    aria-hidden="true"
                    className={cn(
                      "mt-0.5 grid size-[22px] place-items-center rounded-full border-2 bg-surface",
                      checked ? "border-primary" : "border-border",
                    )}
                  >
                    {checked && <span className="size-2.5 rounded-full bg-primary" />}
                  </span>
                  <span className="flex min-w-0 flex-col gap-1">
                    <span className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
                      <span className="flex flex-wrap items-center gap-2">
                        <span className="text-title-sm font-bold text-text">{plan.name}</span>
                        {checked && (
                          <span
                            aria-hidden="true"
                            className="inline-flex items-center gap-1 rounded-sm bg-surface px-1.5 py-0.5 text-caption font-bold text-primary">
                            <Check aria-hidden="true" className="size-3.5" />
                            {t("cadastro:plan.selected")}
                          </span>
                        )}
                      </span>
                      <span className="text-body-sm font-[650] text-text tabular-nums">{priceOf(plan)}</span>
                    </span>
                    {yearlyPaid && (
                      <span className="text-caption text-muted tabular-nums">
                        {t("plano:card.equivalent", { value: formatCents(monthlyEquivalentCents(plan.yearlyCents)) })}
                      </span>
                    )}
                    <span className="text-caption text-muted">{limitsOf(plan)}</span>
                  </span>
                </label>
              );
            })}
          </fieldset>
          <Button type="submit" fullWidth>
            {free ? t("cadastro:plan.continueFree") : t("cadastro:plan.continuePaid")}
          </Button>
          {free && <p className="text-caption text-muted">{t("cadastro:plan.freeNote")}</p>}
        </form>
      )}
    </SignupLayout>
  );
};

export default StepPlan;
