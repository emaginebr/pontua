import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Info } from "lucide-react";
import type { BillingPeriod, PlanCatalogItem } from "../../types/plan";
import { maxDiscountPercent } from "../../utils/plan";
import { PUBLIC_PLANS } from "../../utils/publicPlans";
import { BillingPeriodToggle } from "../BillingPeriodToggle";
import { PlanCard } from "../PlanCard";
import { PLANS_ID, SIGN_UP_ROUTE } from "./landingLinks";
import { SectionHeading } from "./SectionHeading";

/**
 * Planos (components.md §14.6): faixa branca com o `BillingPeriodToggle` (inicia em "Mensal"),
 * um único anúncio `aria-live` na troca e os quatro `PlanCard` públicos (CTA → `/cadastro`).
 * Catálogo fixo no frontend (`PUBLIC_PLANS`) — não há endpoint público.
 */
export const PricingSection = () => {
  const { t } = useTranslation();
  const [period, setPeriod] = useState<BillingPeriod>("monthly");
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
              <PlanCard variant="public" plan={plan} period={period} to={SIGN_UP_ROUTE} />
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
