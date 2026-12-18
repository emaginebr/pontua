/**
 * Regras e mapas da justificativa de falta (feature 012, components.md §22.0/§22.7). Sem JSX: os
 * componentes leem daqui o ícone de cada tipo e quando o dia aceita "Justificar".
 */
import { DoorOpen, Flag, Stethoscope } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import type { DayJustification, JustificationType } from "../types/justification";
import type { DayRecord } from "../types/punch";
import { isNoPunchDay } from "./dayRows";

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
