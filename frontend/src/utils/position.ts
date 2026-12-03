/**
 * Regras de exibição dos cargos arquivados (adendo de cargos da feature 004,
 * docs/design/components.md §13.12).
 */
import type { PositionInfo } from "../types/position";

/** Cargo arquivado (`archivedAt` preenchido). */
export const isArchivedPosition = (position: Pick<PositionInfo, "archivedAt">): boolean =>
  typeof position.archivedAt === "string" && position.archivedAt.length > 0;

/**
 * Pode mostrar "Excluir": nunca teve colaborador. Sem o campo (cache antigo), cai no critério
 * anterior — sem membros hoje — e o 409 do servidor decide.
 */
export const canDeletePosition = (position: Pick<PositionInfo, "hasMemberHistory" | "activeMembers">): boolean =>
  position.hasMemberHistory === undefined ? position.activeMembers === 0 : !position.hasMemberHistory;

/** Ordena por nome (pt-BR). */
export const sortPositions = (items: PositionInfo[]): PositionInfo[] =>
  [...items].sort((a, b) => a.name.localeCompare(b.name, "pt-BR"));
