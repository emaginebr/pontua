import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ArrowRight } from "lucide-react";
import { buttonClasses } from "../buttonStyles";
import { SIGN_UP_ROUTE, useLandingAccess } from "./landingLinks";

const STEPS = [1, 2, 3] as const;

/** CTAs `lg` sobre o navy: empilhados < 600 px, lado a lado ≥ 600 px. */
const CTA = "w-full min-[600px]:w-auto";

/**
 * Chamada final (components.md §14.7): cartão `brand-navy` sólido (`on-dark`: foco `#FDBA74`),
 * os três passos reais do onboarding e os botões `light`/`outline-dark`. ≥ 1024 px: título e
 * botões à esquerda, passos à direita.
 */
export const FinalCta = () => {
  const { t } = useTranslation();
  const access = useLandingAccess("final");
  return (
    <section aria-labelledby="fim-t" className="px-4 py-10 lg:px-6 lg:py-[72px]">
      <div className="mx-auto w-full max-w-content">
        <div className="on-dark relative flex flex-col gap-5 overflow-hidden rounded-xl bg-brand-navy px-5 py-7 text-on-dark lg:grid lg:grid-cols-2 lg:items-center lg:gap-x-12 lg:gap-y-6 lg:px-14 lg:py-12">
          <div className="relative z-[1]">
            <h2 id="fim-t" className="text-title-lg font-[750] tracking-tight lg:text-[2rem] lg:leading-10">
              {t("landing:final.title")}
            </h2>
            <p className="mt-1.5 text-on-dark-muted">{t("landing:final.text")}</p>
          </div>
          <ol className="relative z-[1] flex flex-col gap-3 lg:col-start-2 lg:row-span-2 lg:row-start-1">
            {STEPS.map((step) => (
              <li key={step} className="grid grid-cols-[28px_minmax(0,1fr)] items-start gap-3">
                <span
                  aria-hidden="true"
                  className="grid size-7 place-items-center rounded-full bg-brand-leaf text-[0.8125rem] font-extrabold text-brand-navy"
                >
                  {step}
                </span>
                <span>
                  <strong className="block font-bold">{t(`landing:final.step${step}Title`)}</strong>
                  <span className="block text-[0.9375rem] leading-[1.375rem] text-on-dark-muted">
                    {t(`landing:final.step${step}Text`)}
                  </span>
                </span>
              </li>
            ))}
          </ol>
          <div className="relative z-[1] flex flex-col gap-2 min-[600px]:flex-row min-[600px]:flex-wrap lg:col-start-1">
            <Link to={SIGN_UP_ROUTE} className={buttonClasses({ variant: "light", size: "lg", className: CTA })}>
              {t("landing:final.signUp")}
            </Link>
            <Link to={access.to} className={buttonClasses({ variant: "outline-dark", size: "lg", className: CTA })}>
              {t(access.labelKey)}
              {access.isAuthenticated && <ArrowRight aria-hidden="true" className="size-5" />}
            </Link>
          </div>
          <span
            aria-hidden="true"
            className="pointer-events-none absolute -right-15 -bottom-20 h-40 w-60 -rotate-[18deg] rounded-[100%_0_100%_0] bg-brand-leaf opacity-[0.08]"
          />
        </div>
      </div>
    </section>
  );
};

export default FinalCta;
