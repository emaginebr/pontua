/** Tipos de convite (API › Invitations). */
import type { AuthResult } from "./auth";
import type { CompanySummary } from "./company";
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
  /** Email do convidado (feature 007); nulo = convite só por link */
  inviteeEmail?: string | null;
  /** Último envio do email do convite (nulo = envio em andamento) */
  emailSentAt?: string | null;
}

/** Dados públicos do convite (`GET /api/invitations/{token}`). */
export interface InvitationPublicInfo {
  companyName: string;
  positionName: string;
  /** Equipe em que a pessoa entra ao aceitar (nula se o convite não tem equipe) */
  teamName?: string | null;
  status: InvitationStatus;
  expiresAt: string;
  /** Email do convidado mascarado (`b***@ex.com`), quando o convite tem email (feature 007, R-09) */
  inviteeEmailHint?: string | null;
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
  /** Email do convidado (opcional, ≤ 254): o Pontua envia o convite (feature 007) */
  inviteeEmail?: string;
}

/**
 * `200` de `POST /api/invitations/{token}/accept`: a empresa e, só quando o aceite validou o email
 * da conta (email igual ao do convite), a sessão nova sem a restrição de email (feature 007).
 */
export interface InvitationAcceptResult extends CompanySummary {
  auth?: AuthResult | null;
}
