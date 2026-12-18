/** Tipos do painel de aprovações (API › Approvals). */
import type { DayJustification } from "./justification";
import type { PunchInfo } from "./punch";
import type { TeamRef } from "./team";

/**
 * `missing` = dia útil sem marcação efetiva; `pending` = alguma marcação pendente; `incomplete`
 * (feature 011) = dia anterior a hoje com marcações em número ímpar ou faltando, sem pendente.
 */
export type PanelSituation = "missing" | "pending" | "incomplete";

/** Filtro de situação do painel. */
export type PanelType = PanelSituation | "all";

/** Membro num dia do painel. */
export interface PendingPanelMember {
  memberId: number;
  name: string;
  /** Nome do cargo vigente no dia */
  position: string | null;
  /**
   * Equipes atuais de que o membro é colaborador, em ordem de nome (todas, não só as do gerente);
   * `[]` sem equipe. Opcional: servidores anteriores à revisão T065 (A-10) não mandam o campo —
   * ausente vale como `[]`
   */
  teams?: TeamRef[];
  situation: PanelSituation;
  isWorkDay: boolean;
  /** Todas as marcações do dia */
  punches: PunchInfo[];
  /**
   * Pedido de justificativa aguardando aprovação no dia (feature 012); `null` sem pedido. Ausente em
   * servidores anteriores à 012.
   */
  justification?: DayJustification | null;
}

/** Dia do painel (dias decrescentes; membros por nome). */
export interface PendingPanelDay {
  /** `yyyy-MM-dd` */
  date: string;
  members: PendingPanelMember[];
}

/** `POST .../punches/{id}/approve|reject` */
export interface ReviewInput {
  note?: string | null;
}
