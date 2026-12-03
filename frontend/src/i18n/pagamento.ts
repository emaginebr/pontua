import i18n, { DEFAULT_LANGUAGE } from "./index";
import pagamentoPtBR from "./pagamento.pt-BR.json";

/** Namespace dos textos de pagamento (feature 005). */
export const PAGAMENTO_NAMESPACE = "pagamento";

/**
 * Registra os textos de pagamento. Ficam fora de `pt-BR.json` (como os da landing): este módulo
 * só é importado pelos componentes de pagamento, que vão no chunk da `PlanPage` — fora do
 * precache, já que plano e pagamento só funcionam com conexão. Roda na avaliação do módulo, antes
 * do primeiro render (sem chaves cruas na tela). Idempotente.
 */
export const registerPagamentoTranslations = (): void => {
  if (i18n.hasResourceBundle(DEFAULT_LANGUAGE, PAGAMENTO_NAMESPACE)) return;
  i18n.addResourceBundle(DEFAULT_LANGUAGE, PAGAMENTO_NAMESPACE, pagamentoPtBR, true, true);
};

registerPagamentoTranslations();
