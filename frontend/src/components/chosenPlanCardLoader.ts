/**
 * Import do chunk do `ChosenPlanCard` (cartão + textos `contratacao`, fora do precache). Um só
 * ponto de import para o `LazyChosenPlanCard` e o pré-carregamento da landing usarem o mesmo chunk.
 */
export const loadChosenPlanCard = () => import("./ChosenPlanCard");

/**
 * Pré-carrega o chunk sem bloquear (REVIEW S2): na landing, para que o cartão "Plano escolhido"
 * já esteja disponível ao chegar ao cadastro/login e não empurre o formulário depois. Falha
 * (offline) é ignorada: o `LazyChosenPlanCard` tenta de novo.
 */
export const preloadChosenPlanCard = (): void => {
  loadChosenPlanCard().catch(() => undefined);
};
