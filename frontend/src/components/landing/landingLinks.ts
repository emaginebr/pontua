import type { MouseEvent } from "react";
import { prefersReducedMotion } from "../../utils/displayMode";

/** Destinos da landing pública (components.md §14). */
export const SIGN_UP_ROUTE = "/cadastro";
export const SIGN_IN_ROUTE = "/entrar";

/**
 * Link de texto da landing (cabeçalho e rodapé): alvo de 44 px. Sem `display`, peso nem cor —
 * cada uso declara os seus (`cn` só concatena; `hidden` e `inline-flex` juntos entrariam em conflito).
 */
export const LANDING_LINK =
  "min-h-touch items-center rounded-control px-2.5 text-[0.9375rem] no-underline hover:bg-surface-2";

/** Âncora da seção de planos. */
export const PLANS_ID = "planos";

/**
 * Clique em âncora interna (`#planos`): rola até a seção — suave só sem `prefers-reduced-motion`
 * (§14.1) — e leva o foco para ela, para o teclado continuar dali. Sem JS, o `href` resolve.
 */
export const handleAnchorClick = (event: MouseEvent<HTMLAnchorElement>, id: string): void => {
  const target = document.getElementById(id);
  if (!target) return;
  event.preventDefault();
  target.scrollIntoView?.({ behavior: prefersReducedMotion() ? "auto" : "smooth", block: "start" });
  target.focus({ preventScroll: true });
  window.history.replaceState(window.history.state, "", `#${id}`);
};
