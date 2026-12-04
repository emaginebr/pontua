import i18n, { DEFAULT_LANGUAGE } from "./index";
import cadastroPtBR from "./cadastro.pt-BR.json";

/** Namespace dos textos do assistente de cadastro (feature 007, components.md §17). */
export const CADASTRO_NAMESPACE = "cadastro";

/**
 * Registra os textos do assistente. Ficam fora de `pt-BR.json` (como os de pagamento): só as telas
 * do assistente importam este módulo, e os chunks delas ficam fora do precache (`vite.config.ts`).
 * Roda na avaliação do módulo, antes do primeiro render. Idempotente.
 */
export const registerCadastroTranslations = (): void => {
  if (i18n.hasResourceBundle(DEFAULT_LANGUAGE, CADASTRO_NAMESPACE)) return;
  i18n.addResourceBundle(DEFAULT_LANGUAGE, CADASTRO_NAMESPACE, cadastroPtBR, true, true);
};

registerCadastroTranslations();
