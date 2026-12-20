import type { TFunction } from "i18next";
import type { Holiday } from "../types/holiday";
import { formatYmdShort } from "./dateTime";

/**
 * Textos de feriado usados só pelas telas de feriados (feature 014, fora do precache): abrangência
 * ("Região Curitiba") e alvo da remoção ("a região Curitiba"), no namespace `feriados`.
 */
const targetName = (holiday: Holiday): string => holiday.region?.name ?? holiday.team?.name ?? "";

/** "Empresa inteira" · "Região {nome}" · "Equipe {nome}" */
export const holidayScopeLabel = (t: TFunction, holiday: Holiday): string =>
  t(`feriados:scope.${holiday.scope}`, { name: targetName(holiday) });

/** "a empresa inteira" · "a região {nome}" · "a equipe {nome}" */
export const holidayScopeTarget = (t: TFunction, holiday: Holiday): string =>
  t(`feriados:scopeTarget.${holiday.scope}`, { name: targetName(holiday) });

/** Dia da semana curto, sem ponto ("sex") — a parte antes da vírgula de `formatYmdShort`. */
export const weekdayShort = (ymd: string): string => formatYmdShort(ymd).split(",")[0]?.trim() ?? "";

/** Ano de uma data `yyyy-MM-dd`. */
export const yearOfYmd = (ymd: string): number => Number(ymd.slice(0, 4));
