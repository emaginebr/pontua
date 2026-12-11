import i18n, { DEFAULT_LANGUAGE } from "./index";
import planoPtBR from "./plano.pt-BR.json";

/**
 * Textos da tela de plano e da troca de plano (`plano.card`, `plano.page`, `plano.history`,
 * `plano.modal`, `plano.toasts`, `plano.toggle`, `plano.simulated`). Ficam fora de `pt-BR.json`
 * (feature 009, R-08 — precache): só as telas que funcionam com conexão importam este módulo
 * (`PlanPage`, `PlanChangeModal`, `PlanCard`, `BillingPeriodToggle`, `PaymentModeNotice`, a
 * landing e os passos 4–5 do cadastro), e os chunks delas ficam fora do precache. O que a casca usa
 * (nomes, uso, limites, upgrade, aviso offline da página) continua em `pt-BR.json`. Mescla no
 * namespace `plano` na avaliação do módulo, antes do primeiro render. Idempotente.
 */
export const registerPlanoTranslations = (): void => {
  if (i18n.exists("plano:modal.confirm", { lng: DEFAULT_LANGUAGE })) return;
  for (const [namespace, resources] of Object.entries(planoPtBR)) {
    i18n.addResourceBundle(DEFAULT_LANGUAGE, namespace, resources, true, true);
  }
};

registerPlanoTranslations();
