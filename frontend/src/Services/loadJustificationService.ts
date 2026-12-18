import type JustificationService from "./justificationService";

/**
 * `justificationService` sob demanda (feature 012): as ações de justificativa só funcionam com
 * conexão, então o serviço (e os textos dos toasts, `i18n/justificativa`) fica fora do precache
 * (`vite.config.ts`, `ONLINE_ONLY_PAGES`). Importar o serviço sempre por aqui nos contexts.
 */
export const loadJustificationService = (): Promise<JustificationService> =>
  import("./justificationService").then((module) => module.justificationService);
