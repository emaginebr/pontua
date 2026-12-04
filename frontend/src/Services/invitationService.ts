import type { DateRangeQuery } from "../types/common";
import type {
  InvitationAcceptResult,
  InvitationInfo,
  InvitationInput,
  InvitationPublicInfo,
  InvitationStatus,
} from "../types/invitation";
import { apiFetch, apiRequest } from "./apiClient";
import type { ApiResponse } from "./apiClient";
import { rangeQuery } from "./punchService";

const invitationsPath = (companyId: number): string => `/api/companies/${companyId}/invitations`;

/** Convites (API › Invitations). */
class InvitationService {
  /**
   * Convites do período, opcionalmente filtrados por situação e equipe (responsável: todos;
   * gerente: só os das equipes que gerencia — 403 com equipe não gerenciada).
   */
  async list(
    companyId: number,
    range: DateRangeQuery,
    status?: InvitationStatus | null,
    teamId?: number | null,
  ): Promise<ApiResponse<InvitationInfo[]>> {
    return apiRequest<InvitationInfo[]>(invitationsPath(companyId), {
      query: { ...rangeQuery(range), status: status ?? undefined, teamId: teamId ?? undefined },
      cache: "network-first",
    });
  }

  /** Gera um convite para um cargo e, opcionalmente, uma equipe (validade 1–30 dias, padrão 7). */
  async create(companyId: number, data: InvitationInput): Promise<InvitationInfo> {
    return apiFetch<InvitationInfo>(invitationsPath(companyId), { method: "POST", body: data });
  }

  /** Revoga o convite. */
  async revoke(companyId: number, invitationId: number): Promise<void> {
    await apiFetch<undefined>(`${invitationsPath(companyId)}/${invitationId}/revoke`, { method: "POST" });
  }

  /**
   * Reenvia o email do convite (`202` com o convite e `emailSentAt` atualizado). `409
   * invitation_without_email`/`invitation_not_active`; `429 invitation_email_too_soon
   * { retryAfterSeconds }` (feature 007).
   */
  async sendEmail(companyId: number, invitationId: number): Promise<InvitationInfo> {
    return apiFetch<InvitationInfo>(`${invitationsPath(companyId)}/${invitationId}/send-email`, { method: "POST" });
  }

  /** Dados públicos do convite (sem sessão). */
  async getPublic(token: string): Promise<InvitationPublicInfo> {
    return apiFetch<InvitationPublicInfo>(`/api/invitations/${encodeURIComponent(token)}`, { authenticated: false });
  }

  /**
   * Aceita o convite com a sessão atual (409 = já é membro ativo; 422 = expirado/revogado; 403
   * `email_not_verified`). `auth` só vem quando o aceite validou o email (token novo, 007).
   */
  async accept(token: string): Promise<InvitationAcceptResult> {
    return apiFetch<InvitationAcceptResult>(`/api/invitations/${encodeURIComponent(token)}/accept`, { method: "POST" });
  }
}

export const invitationService = new InvitationService();
export default InvitationService;
