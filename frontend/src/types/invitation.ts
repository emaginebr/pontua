/** Tipos de convite (API › Invitations). */
import type { PositionRef } from "./position";
import type { TeamRef } from "./team";

/** `used` = esgotado (todas as vagas aceitas — feature 004). */
export type InvitationStatus = "active" | "used" | "expired" | "revoked";

/** Convite na visão do responsável ou do gerente da equipe. */
export interface InvitationInfo {
  invitationId: number;
  position: PositionRef;
  /** Equipe do convite (nula = sem equipe ou equipe excluída) */
  team?: TeamRef | null;
  token: string;
  /** Link pronto para compartilhar */
  url: string;
  status: InvitationStatus;
  expiresAt: string;
  acceptedCount: number;
  /** Quantas pessoas podem usar o convite (1–500; feature 004) */
  maxUses: number;
  /** Nome de quem gerou */
  createdBy: string;
  createdAt: string;
}

/** Dados públicos do convite (`GET /api/invitations/{token}`). */
export interface InvitationPublicInfo {
  companyName: string;
  positionName: string;
  /** Equipe em que a pessoa entra ao aceitar (nula se o convite não tem equipe) */
  teamName?: string | null;
  status: InvitationStatus;
  expiresAt: string;
}

/** `POST .../invitations` */
export interface InvitationInput {
  positionId: number;
  /** Equipe do convite (obrigatória para o gerente, que só convida para as que gerencia) */
  teamId?: number;
  /** 1–30, padrão 7 */
  expiresInDays?: number;
  /** Vagas do convite: 1–500, padrão 1 (feature 004) */
  maxUses?: number;
}
