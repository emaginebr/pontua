import i18n, { DEFAULT_LANGUAGE } from "./index";
import justificativaPtBR from "./justificativa.pt-BR.json";

/**
 * Textos da página "Justificar dia" e dos modais "Cancelar pedido/Remover justificativa" (feature
 * 012: `justificativa.modal` — nome mantido da época do modal —, `.page`, `.typeHints`, `.toast`,
 * `.cancelConfirm`, `.removeConfirm`, a recusa em `.panel`). Ficam fora de `pt-BR.json` (precache,
 * teto de 900 KiB): só a `JustifyDayPage`, os modais lazy da 012 e o `justificationService`
 * importam este módulo, todos carregados sob demanda (`ONLINE_ONLY_PAGES`) —
 * os toasts de aprovar/recusar só aparecem depois que o serviço (e estes textos) carregou. O que a
 * casca usa (tipos, situações, ações do `DayCard`, painel) continua em `pt-BR.json`.
 * Mescla no namespace `justificativa` na avaliação do módulo, antes do primeiro render. Idempotente.
 */
export const registerJustificativaTranslations = (): void => {
  if (i18n.exists("justificativa:modal.title", { lng: DEFAULT_LANGUAGE })) return;
  for (const [namespace, resources] of Object.entries(justificativaPtBR)) {
    i18n.addResourceBundle(DEFAULT_LANGUAGE, namespace, resources, true, true);
  }
};

registerJustificativaTranslations();
