import i18n, { DEFAULT_LANGUAGE } from "./index";
import feriadosPtBR from "./feriados.pt-BR.json";

/**
 * Textos de feriados e regiões (feature 014, components.md §24.7): `HolidaysPage`,
 * `HolidayFormPage`, `RegionsPage`, `RegionFormPage` e os toasts do serviço. Ficam fora de
 * `pt-BR.json` (precache, teto de 900 KiB) — esta casa só é importada pelas telas e serviços de
 * feriados, que estão em `ONLINE_ONLY_PAGES` (`vite.config.ts`). O que a casca usa (etiqueta do
 * `DayCard`, atalhos do hub, região na equipe) continua em `pt-BR.json`.
 * Mescla no namespace `feriados` na avaliação do módulo, antes do primeiro render. Idempotente.
 */
export const registerFeriadosTranslations = (): void => {
  if (i18n.exists("feriados:title", { lng: DEFAULT_LANGUAGE })) return;
  for (const [namespace, resources] of Object.entries(feriadosPtBR)) {
    i18n.addResourceBundle(DEFAULT_LANGUAGE, namespace, resources, true, true);
  }
};

registerFeriadosTranslations();
