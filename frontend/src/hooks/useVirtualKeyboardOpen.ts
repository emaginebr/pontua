import { useSyncExternalStore } from "react";

/** Diferença mínima (px) entre a janela e a área visível para considerar o teclado aberto. */
export const KEYBOARD_THRESHOLD = 150;

const isOpen = (): boolean => {
  if (typeof window === "undefined" || !window.visualViewport) return false;
  const viewport = window.visualViewport;
  // Zoom por pinça também encolhe a área visível: só conta como teclado sem zoom (escala ≈ 1)
  if (viewport.scale > 1.01) return false;
  return viewport.height < window.innerHeight - KEYBOARD_THRESHOLD;
};

const subscribe = (onChange: () => void): (() => void) => {
  const viewport = typeof window === "undefined" ? undefined : window.visualViewport;
  if (!viewport) return () => undefined;
  viewport.addEventListener("resize", onChange);
  return () => viewport.removeEventListener("resize", onChange);
};

/**
 * `true` enquanto o teclado virtual cobre parte da tela (components.md §21.5): a área visível
 * (`visualViewport.height`) fica mais de 150 px menor que a janela. Sem `visualViewport`
 * (navegador antigo) é sempre `false` — a barra de ação continua visível.
 */
export const useVirtualKeyboardOpen = (): boolean => useSyncExternalStore(subscribe, isOpen, () => false);

export default useVirtualKeyboardOpen;
