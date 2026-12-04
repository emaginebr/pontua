import { Suspense, lazy } from "react";
import type { ComponentType } from "react";
import type { ChosenPlanCardProps } from "./ChosenPlanCard";
import { loadChosenPlanCard } from "./chosenPlanCardLoader";

/**
 * `ChosenPlanCard` sob demanda: o chunk (cartão + textos `contratacao`) fica fora do precache
 * (`vite.config.ts`), pois só aparece para quem chegou pela escolha de um plano na landing, com
 * conexão. Sem o chunk (offline), a tela segue sem o cartão — igual a hoje.
 */
const ChosenPlanCard = lazy(async (): Promise<{ default: ComponentType<ChosenPlanCardProps> }> => {
  try {
    return await loadChosenPlanCard();
  } catch {
    return { default: () => null };
  }
});

export const LazyChosenPlanCard = (props: ChosenPlanCardProps) => (
  <Suspense fallback={null}>
    <ChosenPlanCard {...props} />
  </Suspense>
);

export default LazyChosenPlanCard;
