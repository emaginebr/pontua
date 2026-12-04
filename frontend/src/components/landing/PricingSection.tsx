import { useEffect, useMemo, useState } from "react";
import { useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Info } from "lucide-react";
import type { BillingPeriod, PlanCatalogItem } from "../../types/plan";
import { maxDiscountPercent } from "../../utils/plan";
import { PLAN_PERIOD_PARAM, PLAN_PERIOD_VALUES, signUpPathForPlan } from "../../utils/planIntent";
import { PUBLIC_PLANS } from "../../utils/publicPlans";
import { BillingPeriodToggle } from "../BillingPeriodToggle";
import { preloadChosenPlanCard } from "../chosenPlanCardLoader";
import { PlanCard } from "../PlanCard";
import { PLANS_ID, SIGN_UP_ROUTE } from "./landingLinks";
import { SectionHeading } from "./SectionHeading";

/**
 * Planos (components.md §14.6): faixa branca com o `BillingPeriodToggle` (inicia em "Mensal"),
 * um único anúncio `aria-live` na troca e os quatro `PlanCard` públicos. CTA (006, R-01): planos
 * pagos → `/cadastro?plano=<code>&periodo=<mensal|anual>` na periodicidade do toggle; Grátis →
 * `/cadastro`.
 * Catálogo fixo no frontend (`PUBLIC_PLANS`) — não há endpoint público.
 */
export const PricingSection = () => {
  const { t } = useTranslation();
  const location = useLocation();
  // "Trocar plano" do cadastro (006, §16.2) volta com `?periodo=<mensal|anual>#planos`
  const [period, setPeriod] = useState<BillingPeriod>(() =>
    new URLSearchParams(location.search).get(PLAN_PERIOD_PARAM) === PLAN_PERIOD_VALUES.yearly ? "yearly" : "monthly",
  );

  // Chegou com `#planos` (navegação do app não rola sozinha até a âncora): rola e foca a seção,
  // só na chegada
  const [arrivedAtPlans] = useState(() => location.hash === `#${PLANS_ID}`);
  useEffect(() => {
    if (!arrivedAtPlans) return;
    const section = document.getElementById(PLANS_ID);
    section?.scrollIntoView?.({ block: "start" });
    section?.focus({ preventScroll: true });
  }, [arrivedAtPlans]);
  // Pré-carrega o cartão "Plano escolhido" do cadastro/login quando o navegador estiver ocioso
  // (REVIEW S2): ao clicar em "Contratar" o cartão já aparece com o formulário, sem salto de
  // layout. Só o cache HTTP/runtime guarda o chunk (fora do precache).
  useEffect(() => {
    if (typeof window.requestIdleCallback === "function") {
      const handle = window.requestIdleCallback(preloadChosenPlanCard, { timeout: 4000 });
      return () => window.cancelIdleCallback(handle);
    }
    const timer = window.setTimeout(preloadChosenPlanCard, 2000);
    return () => window.clearTimeout(timer);
  }, []);

  // Vazio no carregamento; só a troca é anunciada (os cartões não são regiões vivas)
  const [announcement, setAnnouncement] = useState("");

  const plans = useMemo<PlanCatalogItem[]>(
    () => PUBLIC_PLANS.map((plan) => ({ ...plan, name: t(`plano:names.${plan.code}`) })),
    [t],
  );

  const changePeriod = (value: BillingPeriod) => {
    if (value === period) return;
    setPeriod(value);
    setAnnouncement(value === "yearly" ? t("landing:pricing.announceYearly") : t("landing:pricing.announceMonthly"));
  };

  return (
    <section
      id={PLANS_ID}
      tabIndex={-1}
      aria-labelledby="planos-t"
      className="scroll-mt-16 border-y border-separator bg-surface px-4 py-10 lg:scroll-mt-[72px] lg:px-6 lg:py-[72px]"
    >
      <div className="mx-auto w-full max-w-content">
        <SectionHeading id="planos-t" label={t("landing:pricing.label")} title={t("landing:pricing.title")} centered>
          {t("landing:pricing.text")}
        </SectionHeading>
        <BillingPeriodToggle
          value={period}
          onChange={changePeriod}
          maxDiscountPercent={maxDiscountPercent(plans)}
          label={t("landing:pricing.toggleLabel")}
          className="mx-auto mb-5 max-w-[400px]"
        />
        <p className="sr-only" aria-live="polite">
          {announcement}
        </p>
        <ul aria-label={t("plano:page.gridLabel")} className="grid grid-cols-1 gap-3 lg:grid-cols-4 lg:gap-4">
          {plans.map((plan) => (
            <li key={plan.code}>
              <PlanCard variant="public" plan={plan} period={period} to={signUpPathForPlan(plan.code, period, SIGN_UP_ROUTE)} />
            </li>
          ))}
        </ul>
        <p className="mt-4 flex items-start gap-2.5 text-body-sm text-muted">
          <Info aria-hidden="true" className="mt-px size-[18px] shrink-0 text-primary" />
          <span>{t("landing:pricing.note")}</span>
        </p>
      </div>
    </section>
  );
};

export default PricingSection;
