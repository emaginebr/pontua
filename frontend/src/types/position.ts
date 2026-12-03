/** Tipos de cargo (API › Positions). */
import type { PositionScheduleInput, ScheduleInfo } from "./schedule";

/** Referência curta a um cargo. */
export interface PositionRef {
  positionId: number;
  name: string;
}

/** Situação pedida em `GET .../positions?status=` (padrão `active`). */
export type PositionStatusFilter = "active" | "archived" | "all";

/** Cargo com a jornada vigente hoje e o número de membros ativos. */
export interface PositionInfo {
  positionId: number;
  name: string;
  activeMembers: number;
  /**
   * `YYYY-MM-DD` (fuso da empresa) em que o cargo foi arquivado; `null` = ativo (adendo de cargos
   * da feature 004). Opcional no tipo: o cache offline gravado antes do campo existir não o traz —
   * ausência = ativo.
   */
  archivedAt?: string | null;
  /**
   * `true` se algum membro já esteve no cargo em qualquer data (impede a exclusão; o app só mostra
   * "Excluir" quando `false`). Opcional pelo mesmo motivo de `archivedAt`.
   */
  hasMemberHistory?: boolean;
  /** A versão vigente hoje registra ponto (`false` = "Não registra ponto") */
  recordsPunches: boolean;
  /** Versão vigente hoje (nula só se todas começarem no futuro) */
  currentSchedule: ScheduleInfo | null;
  /** Todas as versões, mais recente primeiro — só no detalhe */
  scheduleHistory?: ScheduleInfo[];
}

/** `POST .../positions` */
export interface PositionInput {
  name: string;
  schedule: PositionScheduleInput;
}

/** `PUT .../positions/{id}` */
export interface PositionRenameInput {
  name: string;
}
