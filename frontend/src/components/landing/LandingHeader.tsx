import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ArrowRight } from "lucide-react";
import { BrandHomeLink } from "../BrandHomeLink";
import { buttonClasses } from "../buttonStyles";
import { LANDING_LINK, PLANS_ID, SIGN_UP_ROUTE, handleAnchorClick, useLandingAccess } from "./landingLinks";

/**
 * Cabeçalho fixo da landing (components.md §14.2 e §21.2): logomarca-link (`/` sem sessão, `/app`
 * com sessão), "Planos" (só ≥ 600 px) e, sem sessão, "Entrar" e "Criar conta"; com sessão, um só
 * botão "Abrir o app". Abaixo de 600 px, "Planos" vira "Ver planos e preços" no hero.
 */
export const LandingHeader = () => {
  const { t } = useTranslation();
  const access = useLandingAccess("nav");
  return (
    <header className="sticky top-0 z-(--z-nav) border-b border-separator bg-surface">
      <div className="mx-auto flex min-h-16 w-full max-w-content items-center gap-2 pr-3 pl-4 lg:min-h-[72px] lg:px-6">
        <BrandHomeLink logoClassName="block h-7 w-auto lg:h-[34px]" className="mr-auto -ml-1.5" />
        <nav aria-label={t("landing:nav.label")} className="flex items-center gap-2">
          <a
            href={`#${PLANS_ID}`}
            onClick={(event) => handleAnchorClick(event, PLANS_ID)}
            className={`${LANDING_LINK} hidden font-[650] text-text min-[600px]:inline-flex`}
          >
            {t("landing:nav.plans")}
          </a>
          {access.isAuthenticated ? (
            <Link to={access.to} className={buttonClasses({ variant: "primary", size: "sm", className: "ml-1 gap-1.5" })}>
              {t(access.labelKey)}
              <ArrowRight aria-hidden="true" className="size-5" />
            </Link>
          ) : (
            <>
              <Link to={access.to} className={`${LANDING_LINK} inline-flex font-[650] text-text`}>
                {t(access.labelKey)}
              </Link>
              <Link to={SIGN_UP_ROUTE} className={buttonClasses({ variant: "primary", size: "sm", className: "ml-1" })}>
                {t("landing:nav.signUp")}
              </Link>
            </>
          )}
        </nav>
      </div>
    </header>
  );
};

export default LandingHeader;
