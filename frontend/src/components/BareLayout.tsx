import type { ReactNode } from "react";
import { Link, Outlet } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { UserRound } from "lucide-react";
import { paths } from "../routes/paths";
import { BrandHomeLink } from "./BrandHomeLink";
import { buttonClasses } from "./buttonStyles";
import { OfflineBanner } from "./OfflineBanner";
import { SkipLink } from "./SkipLink";

export interface BareLayoutProps {
  children?: ReactNode;
}

/**
 * Casca do usuário autenticado sem empresa (mockup welcome.html): só a barra superior com a
 * logo e "Minha conta" — a navegação depende da empresa ativa.
 */
export const BareLayout = ({ children }: BareLayoutProps) => {
  const { t } = useTranslation();
  return (
    <div className="flex min-h-dvh flex-col bg-bg">
      <SkipLink />
      <header className="sticky top-0 z-(--z-nav) flex h-topbar items-center gap-2 border-b border-separator bg-surface pr-2 pl-2.5 lg:pl-4.5">
        <BrandHomeLink logoClassName="h-7 w-auto" />
        <div className="flex-1" />
        <Link to={paths.account()} aria-label={t("comum:nav.account")} className={buttonClasses({ variant: "icon" })}>
          <UserRound aria-hidden="true" className="size-6" />
        </Link>
      </header>
      <OfflineBanner />
      <main id="conteudo" tabIndex={-1} className="flex-1 px-4 pt-4 pb-10 lg:px-6 lg:pt-8">
        <div className="mx-auto w-full max-w-form">{children ?? <Outlet />}</div>
      </main>
    </div>
  );
};

export default BareLayout;
