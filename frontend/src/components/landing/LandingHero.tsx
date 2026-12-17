import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ArrowDown, ArrowRight, CircleCheck, Smartphone } from "lucide-react";
import { buttonClasses } from "../buttonStyles";
import { PLANS_ID, SIGN_UP_ROUTE, handleAnchorClick, useLandingAccess } from "./landingLinks";
import { ProductPreview } from "./ProductPreview";

/** CTAs `lg`: empilhados e `w-full` < 600 px; lado a lado ≥ 600 px. */
const CTA = "w-full min-[600px]:w-auto";

/**
 * Hero (components.md §14.3): selo, `h1` com o trecho final em `brand-green`, lead, CTAs
 * "Criar conta grátis"/"Já tenho conta" ("Abrir o app" com sessão, §21.2), fatos curtos e,
 * ≥ 1024 px, a prévia à direita.
 */
export const LandingHero = () => {
  const { t } = useTranslation();
  const access = useLandingAccess("hero");
  return (
    <section aria-labelledby="hero-t" className="px-4 pt-7 pb-10 lg:px-6 lg:pt-14 lg:pb-16">
      <div className="mx-auto flex w-full max-w-content flex-col gap-8 lg:grid lg:grid-cols-[minmax(0,1.15fr)_minmax(0,0.85fr)] lg:items-center lg:gap-12">
        <div className="flex flex-col gap-4 lg:gap-5">
          <p className="inline-flex min-h-7 items-center gap-1.5 self-start rounded-full bg-primary-soft px-3 text-[0.8125rem] font-bold text-primary">
            <Smartphone aria-hidden="true" className="size-4" />
            {t("landing:hero.eyebrow")}
          </p>
          <h1 id="hero-t" className="text-[2rem] leading-10 font-[750] tracking-tight text-text lg:text-5xl lg:leading-14">
            {t("landing:hero.titleStart")} <em className="text-brand-green not-italic">{t("landing:hero.titleHighlight")}</em>
          </h1>
          <p className="max-w-[52ch] text-[1.0625rem] leading-[1.625rem] text-muted lg:text-[1.1875rem] lg:leading-[1.875rem]">
            {t("landing:hero.lead")}
          </p>
          <div className="mt-1 flex flex-col gap-2 min-[600px]:flex-row min-[600px]:flex-wrap">
            <Link to={SIGN_UP_ROUTE} className={buttonClasses({ variant: "primary", size: "lg", className: CTA })}>
              {t("landing:hero.signUp")}
            </Link>
            <Link to={access.to} className={buttonClasses({ variant: "secondary", size: "lg", className: CTA })}>
              {t(access.labelKey)}
              {access.isAuthenticated && <ArrowRight aria-hidden="true" className="size-5" />}
            </Link>
          </div>
          <ul className="flex flex-wrap gap-x-4 gap-y-1.5 text-body-sm font-[550] text-muted">
            {[t("landing:hero.factFree"), t("landing:hero.factInstall")].map((fact) => (
              <li key={fact} className="inline-flex items-center gap-1.5">
                <CircleCheck aria-hidden="true" className="size-4 text-success" />
                {fact}
              </li>
            ))}
          </ul>
          <a
            href={`#${PLANS_ID}`}
            onClick={(event) => handleAnchorClick(event, PLANS_ID)}
            className={buttonClasses({ variant: "tertiary", className: "self-start pl-0! min-[600px]:hidden" })}
          >
            <ArrowDown aria-hidden="true" className="size-5" />
            {t("landing:hero.seePlans")}
          </a>
        </div>

        <ProductPreview />
      </div>
    </section>
  );
};

export default LandingHero;
