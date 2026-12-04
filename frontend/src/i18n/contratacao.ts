import i18n, { DEFAULT_LANGUAGE } from "./index";
import contratacaoPtBR from "./contratacao.pt-BR.json";

/**
 * Textos da contratação a partir do cadastro (feature 006, components.md §16): `auth.chosenPlan`,
 * `empresa.newWithPlan.next`, `plano.contract` e `plano.intent`. Ficam fora de `pt-BR.json` (como
 * os da landing e de pagamento): só o `ChosenPlanCard`, a `ContractPlanPage` e o
 * `PlanIntentNotice` importam este módulo, e os chunks ficam fora do precache (`vite.config.ts`). Mescla nas chaves dos namespaces existentes,
 * na avaliação do módulo, antes do primeiro render. Idempotente.
 */
export const registerContratacaoTranslations = (): void => {
  if (i18n.exists("auth:chosenPlan.title", { lng: DEFAULT_LANGUAGE })) return;
  for (const [namespace, resources] of Object.entries(contratacaoPtBR)) {
    i18n.addResourceBundle(DEFAULT_LANGUAGE, namespace, resources, true, true);
  }
};

registerContratacaoTranslations();
