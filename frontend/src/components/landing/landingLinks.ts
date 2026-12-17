import type { MouseEvent } from "react";
import { PLANS_ANCHOR, paths } from "../../routes/paths";
import { useAuth } from "../../hooks/useAuth";
import { prefersReducedMotion } from "../../utils/displayMode";

/** Destinos da landing pública (components.md §14). */
export const SIGN_UP_ROUTE = paths.signup();
export const SIGN_IN_ROUTE = paths.login();

/**
 * Link de texto da landing (cabeçalho e rodapé): alvo de 44 px. Sem `display`, peso nem cor —
 * cada uso declara os seus (`cn` só concatena; `hidden` e `inline-flex` juntos entrariam em conflito).
 */
export const LANDING_LINK =
  "min-h-touch items-center rounded-control px-2.5 text-[0.9375rem] no-underline hover:bg-surface-2 active:bg-pressed";

/** Lugar da landing com a chamada de entrada ("Entrar"/"Já tenho conta" ou "Abrir o app"). */
export type LandingAccessPlace = "nav" | "hero" | "final" | "footer";

const SIGN_IN_KEYS: Record<LandingAccessPlace, string> = {
  nav: "landing:nav.signIn",
  hero: "landing:hero.signIn",
  final: "landing:final.signIn",
  footer: "landing:nav.signIn",
};

/** Resultado de `useLandingAccess`. */
export interface LandingAccess {
  /** Sessão guardada no navegador (feature 010: a raiz não redireciona mais quem tem sessão). */
  isAuthenticated: boolean;
  to: string;
  labelKey: string;
}

/**
 * Regra única da chamada de entrada da landing (components.md §21.2, US1 cenário 2): com sessão
 * vira "Abrir o app" → `/app`; sem sessão continua "Entrar"/"Já tenho conta" → `/login`.
 */
export const useLandingAccess = (place: LandingAccessPlace): LandingAccess => {
  const { isAuthenticated } = useAuth();
  return isAuthenticated
    ? { isAuthenticated, to: paths.app(), labelKey: `landing:${place}.openApp` }
    : { isAuthenticated, to: SIGN_IN_ROUTE, labelKey: SIGN_IN_KEYS[place] };
};

/** Âncora da seção de planos. */
export const PLANS_ID = PLANS_ANCHOR;

/**
 * Clique em âncora interna (`#plans`): rola até a seção — suave só sem `prefers-reduced-motion`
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
