/** Media query do app instalado (PWA aberto pela tela inicial). */
export const STANDALONE_QUERY = "(display-mode: standalone)";

interface NavigatorWithStandalone extends Navigator {
  /** Safari do iOS: `true` quando aberto pela Tela de Início */
  standalone?: boolean;
}

/**
 * O app roda instalado (standalone): `display-mode: standalone` ou, no iOS, `navigator.standalone`.
 * Usado no aviso de instalação e para levar o PWA sem sessão direto a `/entrar` em vez da landing.
 */
export const isStandaloneDisplay = (): boolean => {
  if (typeof window === "undefined") return false;
  return (
    (typeof window.matchMedia === "function" && window.matchMedia(STANDALONE_QUERY).matches) ||
    (navigator as NavigatorWithStandalone).standalone === true
  );
};

/** O usuário pediu menos movimento (`prefers-reduced-motion: reduce`). */
export const prefersReducedMotion = (): boolean =>
  typeof window !== "undefined" &&
  typeof window.matchMedia === "function" &&
  window.matchMedia("(prefers-reduced-motion: reduce)").matches;
