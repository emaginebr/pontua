import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { paths } from "../../routes/paths";
import { LOGO_HEIGHT, LOGO_SRC, LOGO_WIDTH } from "../../utils/assets";
import { buttonClasses } from "../buttonStyles";
import { LANDING_LINK, PLANS_ID, SIGN_IN_ROUTE, SIGN_UP_ROUTE, handleAnchorClick } from "./landingLinks";

/**
 * Cabeçalho fixo da landing (components.md §14.2): logo → `/`, "Planos" (só ≥ 600 px), "Entrar" e
 * "Criar conta". Abaixo de 600 px, "Planos" vira "Ver planos e preços" no hero.
 */
export const LandingHeader = () => {
  const { t } = useTranslation();
  return (
    <header className="sticky top-0 z-(--z-nav) border-b border-separator bg-surface">
      <div className="mx-auto flex min-h-16 w-full max-w-content items-center gap-1 pr-3 pl-4 lg:min-h-[72px] lg:gap-2 lg:px-6">
        <Link to={paths.home()} className="mr-auto inline-flex min-h-touch items-center rounded-sm">
          <img
            src={LOGO_SRC}
            alt={t("landing:homeLink")}
            width={LOGO_WIDTH}
            height={LOGO_HEIGHT}
            className="block h-7 w-auto lg:h-[34px]"
          />
        </Link>
        <nav aria-label={t("landing:nav.label")} className="flex items-center gap-1">
          <a
            href={`#${PLANS_ID}`}
            onClick={(event) => handleAnchorClick(event, PLANS_ID)}
            className={`${LANDING_LINK} hidden font-[650] text-text min-[600px]:inline-flex`}
          >
            {t("landing:nav.plans")}
          </a>
          <Link to={SIGN_IN_ROUTE} className={`${LANDING_LINK} inline-flex font-[650] text-text`}>
            {t("landing:nav.signIn")}
          </Link>
          <Link to={SIGN_UP_ROUTE} className={buttonClasses({ variant: "primary", size: "sm", className: "ml-1" })}>
            {t("landing:nav.signUp")}
          </Link>
        </nav>
      </div>
    </header>
  );
};

export default LandingHeader;
