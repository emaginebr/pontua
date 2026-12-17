import type { MouseEvent, ReactNode } from "react";
import { Link, useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { useAuth } from "../hooks/useAuth";
import { paths } from "../routes/paths";
import { LOGO_HEIGHT, LOGO_SRC, LOGO_SYMBOL_SRC, LOGO_WIDTH } from "../utils/assets";
import { cn } from "../utils/cn";
import { prefersReducedMotion } from "../utils/displayMode";

export interface BrandHomeLinkProps {
  /** `symbol` = símbolo 28 × 28; `wordmark` = logomarca completa (altura por `logoClassName`). */
  variant?: "symbol" | "wordmark";
  /** Altura da imagem (cada layout mantém a sua). */
  logoClassName?: string;
  /** `onDark` = logomarca no selo branco sobre o painel navy. */
  tone?: "light" | "onDark";
  /** Posição (margens, `self-start`, `mr-auto`). */
  className?: string;
  /** Conteúdo extra dentro do mesmo link, depois da imagem (ex.: o texto "Pontua" do cadastro). */
  children?: ReactNode;
}

/**
 * Logomarca-link única dos cabeçalhos e menus (components.md §21.1, FR-005/FR-006): com sessão
 * guardada leva a `/app` ("Pontua — início do app"), sem sessão à raiz ("Pontua — página inicial").
 * A imagem é decorativa (`alt=""`): o nome vem do `aria-label`. Já na landing, rola ao topo.
 */
export const BrandHomeLink = ({
  variant = "wordmark",
  logoClassName = "h-7 w-auto",
  tone = "light",
  className,
  children,
}: BrandHomeLinkProps) => {
  const { t } = useTranslation();
  const { isAuthenticated } = useAuth();
  const { pathname } = useLocation();
  const to = isAuthenticated ? paths.app() : paths.home();
  const isCurrent = pathname === to;

  const handleClick = (event: MouseEvent<HTMLAnchorElement>) => {
    if (!isCurrent || to !== paths.home()) return;
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0) return;
    event.preventDefault();
    window.scrollTo({ top: 0, behavior: prefersReducedMotion() ? "auto" : "smooth" });
  };

  const box =
    tone === "onDark"
      ? "inline-flex rounded-lg bg-surface px-[18px] py-3.5 hover:bg-surface-2 active:bg-surface-2"
      : cn(
          "inline-flex items-center justify-center rounded-control hover:bg-surface-2 active:bg-pressed",
          variant === "symbol" && !children ? "size-touch min-h-touch min-w-touch px-0" : "min-h-touch min-w-touch px-1.5",
        );

  return (
    <Link
      to={to}
      aria-label={t(isAuthenticated ? "comum:brandHome.app" : "comum:brandHome.site")}
      aria-current={isCurrent ? "page" : undefined}
      onClick={handleClick}
      className={cn(box, "no-underline transition-colors duration-(--pt-duration-fast)", className)}
    >
      {variant === "symbol" ? (
        <img src={LOGO_SYMBOL_SRC} alt="" width={28} height={28} className="size-7" />
      ) : (
        <img src={LOGO_SRC} alt="" width={LOGO_WIDTH} height={LOGO_HEIGHT} className={logoClassName} />
      )}
      {children}
    </Link>
  );
};

export default BrandHomeLink;
