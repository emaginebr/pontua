import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { LOGO_HEIGHT, LOGO_SRC, LOGO_WIDTH } from "../../utils/assets";
import { LANDING_LINK, PLANS_ID, SIGN_UP_ROUTE, handleAnchorClick, useLandingAccess } from "./landingLinks";

const FOOTER_LINK = `${LANDING_LINK} inline-flex text-body-sm font-semibold text-muted`;

/**
 * Rodapé (components.md §14.8): logo, links (Planos · Entrar/"Abrir o app" com sessão, §21.2 ·
 * Criar conta) e o aviso de direitos.
 */
export const LandingFooter = () => {
  const { t } = useTranslation();
  const access = useLandingAccess("footer");
  return (
    <footer className="mt-auto border-t border-separator bg-surface px-4 py-6 lg:px-6 lg:py-7">
      <div className="mx-auto flex w-full max-w-content flex-col gap-3 lg:flex-row lg:items-center lg:justify-between lg:gap-6">
        <img
          src={LOGO_SRC}
          alt=""
          width={LOGO_WIDTH}
          height={LOGO_HEIGHT}
          className="block h-7 w-auto self-start lg:self-center"
        />
        <nav aria-label={t("landing:footer.label")} className="-ml-2.5 flex flex-wrap gap-x-2">
          <a href={`#${PLANS_ID}`} onClick={(event) => handleAnchorClick(event, PLANS_ID)} className={FOOTER_LINK}>
            {t("landing:nav.plans")}
          </a>
          <Link to={access.to} className={FOOTER_LINK}>
            {t(access.labelKey)}
          </Link>
          <Link to={SIGN_UP_ROUTE} className={FOOTER_LINK}>
            {t("landing:nav.signUp")}
          </Link>
        </nav>
        <small className="text-[0.8125rem] text-muted">
          {t("landing:footer.copyright", { year: new Date().getFullYear() })}
        </small>
      </div>
    </footer>
  );
};

export default LandingFooter;
