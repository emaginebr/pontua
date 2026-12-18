/** Tipos da justificativa de falta (feature 012, specs/012-justificativa-falta/contracts/api.md). */

/** Motivo do dia justificado: Dispensa, Feriado ou Justificativa médica. */
export type JustificationType = "dayOff" | "holiday" | "medical";

/**
 * `pending` aguarda o responsável; `approved` zera o previsto do dia; `rejected` volta à situação
 * calculada; `cancelled` = cancelada pelo autor ou removida pelo responsável.
 */
export type JustificationStatus = "pending" | "approved" | "rejected" | "cancelled";

/** Quem registrou/decidiu. */
export interface JustificationActor {
  memberId: number;
  name: string;
}

/** `DayJustificationInfo` da API. */
export interface DayJustification {
  justificationId: number;
  memberId: number;
  /** `yyyy-MM-dd` */
  date: string;
  type: JustificationType;
  status: JustificationStatus;
  note: string | null;
  createdBy: JustificationActor;
  createdAt: string;
  /** Quem decidiu (aprovou/recusou) ou removeu; `null` enquanto aguarda */
  reviewedBy: JustificationActor | null;
  reviewedAt: string | null;
  reviewNote: string | null;
}

/** Corpo de `POST justifications/me` e `POST members/{memberId}/justifications`. */
export interface DayJustificationInput {
  date: string;
  type: JustificationType;
  note: string | null;
}
