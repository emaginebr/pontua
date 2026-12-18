/**
 * Regras e mapas da justificativa de falta (feature 012, components.md §22.0/§22.7). Sem JSX: os
 * componentes leem daqui o ícone de cada tipo e quando o dia aceita "Justificar".
 */
import { DoorOpen, Flag, Stethoscope } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import type { DayJustification, JustificationType } from "../types/justification";
import type { DayRecord } from "../types/punch";
import i18n from "../i18n";
import { isNoPunchDay } from "./dayRows";
import { hhmmToMinutes, splitMinutes } from "./duration";

/** "4 h", "1 h 30 min" ou "45 min" (feature 013). */
export const formatJustifiedDuration = (totalMinutes: number): string => {
  const { hours, minutes } = splitMinutes(totalMinutes);
  if (hours === 0) return i18n.t("justificativa:duration.minutes", { minutes });
  if (minutes === 0) return i18n.t("justificativa:duration.hours", { hours });
  return i18n.t("justificativa:duration.hoursMinutes", { hours, minutes });
};

/**
 * Minutos do intervalo `"HH:mm"`–`"HH:mm"`; `null` se algum horário for inválido ou se o fim não
 * for depois do início (sem cruzar a meia-noite, research R-03).
 */
export const partialRangeMinutes = (startTime: string, endTime: string): number | null => {
  const start = hhmmToMinutes(startTime);
  const end = hhmmToMinutes(endTime);
  if (start === null || end === null || end <= start) return null;
  return end - start;
};

/**
 * "08:00–12:00 (4 h)" para a parcial; `null` para o dia inteiro. A duração vem de `partialMinutes`
 * (servidor) e, na falta, do próprio intervalo.
 */
export const formatJustificationRange = (
  justification: Pick<DayJustification, "startTime" | "endTime" | "partialMinutes">,
): string | null => {
  if (!justification.startTime || !justification.endTime) return null;
  // Contrato: "HH:mm"; corta segundos por segurança
  const startTime = justification.startTime.slice(0, 5);
  const endTime = justification.endTime.slice(0, 5);
  const minutes = justification.partialMinutes ?? partialRangeMinutes(startTime, endTime);
  const range = `${startTime}–${endTime}`;
  return minutes === null ? range : i18n.t("justificativa:partialRange", { range, duration: formatJustifiedDuration(minutes) });
};

/** Ordem das opções no modal. */
export const JUSTIFICATION_TYPES: readonly JustificationType[] = ["dayOff", "holiday", "medical"];

/** Ícone de cada tipo (sempre `aria-hidden`; o texto vai junto). */
export const JUSTIFICATION_ICON: Record<JustificationType, LucideIcon> = {
  dayOff: DoorOpen,
  holiday: Flag,
  medical: Stethoscope,
};

/** Limite da observação (contrato §2). */
export const JUSTIFICATION_NOTE_MAX_LENGTH = 500;

/** Status da API quando o dia já tem justificativa ativa ou a justificativa já mudou (409). */
export const JUSTIFICATION_CONFLICT_STATUS = 409;

/** Justificativa que vale no dia (aguardando ou aprovada); recusada/cancelada não bloqueia novo pedido. */
export const isActiveJustification = (justification: DayJustification | null | undefined): boolean =>
  justification?.status === "pending" || justification?.status === "approved";

/**
 * Dia que aceita "Justificar" (FR-010, §22.3c): dia de trabalho de cargo que registra ponto e sem
 * justificativa ativa; até hoje, salvo `allowFuture` (spec US1 cenário 4: o responsável registra uma
 * dispensa combinada para a próxima semana). A janela de datas de cada tela (ex.: data de entrada,
 * limite retroativo) fica com a tela.
 */
export const canJustifyDay = (day: DayRecord, today: string, allowFuture = false): boolean =>
  day.isWorkDay &&
  !isNoPunchDay(day) &&
  (allowFuture || day.date <= today) &&
  !isActiveJustification(day.justification);
