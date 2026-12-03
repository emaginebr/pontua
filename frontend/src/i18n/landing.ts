import i18n, { DEFAULT_LANGUAGE } from "./index";
import landingPtBR from "./landing.pt-BR.json";

/** Namespace da landing pública (inclui `planCard.*`, textos do `PlanCard` público). */
export const LANDING_NAMESPACE = "landing";

/**
 * Registra os textos da landing. Fica fora de `pt-BR.json` para não pesar no chunk inicial nem no
 * precache: este módulo só é importado pelo chunk da `LandingPage` e roda na avaliação do módulo,
 * antes do primeiro render (sem chaves cruas na tela). Idempotente.
 */
export const registerLandingTranslations = (): void => {
  if (i18n.hasResourceBundle(DEFAULT_LANGUAGE, LANDING_NAMESPACE)) return;
  i18n.addResourceBundle(DEFAULT_LANGUAGE, LANDING_NAMESPACE, landingPtBR, true, true);
};

registerLandingTranslations();
