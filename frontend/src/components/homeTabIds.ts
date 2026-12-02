/** Abas da tela principal (components.md §12.2) — fora do `.tsx` para o Fast Refresh. */
export type HomeTab = "ponto" | "equipes";

/** Ordem das abas (setas, Home/End). */
export const HOME_TABS: HomeTab[] = ["ponto", "equipes"];

/** `id` da aba e do painel (os painéis usam `aria-labelledby` → aba). */
export const HOME_TAB_IDS: Record<HomeTab, { tab: string; panel: string }> = {
  ponto: { tab: "aba-ponto", panel: "painel-ponto" },
  equipes: { tab: "aba-equipes", panel: "painel-equipes" },
};
