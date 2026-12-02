import type {
  CollaboratorStatus,
  MemberPick,
  TeamDetail,
  TeamInfo,
  TeamInput,
  TeamManagerInput,
  TeamMembersInput,
  TeamOverview,
} from "../types/team";
import { apiFetch, apiRequest } from "./apiClient";
import type { ApiResponse } from "./apiClient";

const teamsPath = (companyId: number): string => `/api/companies/${companyId}/teams`;

/** Equipes da empresa, colaboradores e gerentes (API › Teams). */
class TeamService {
  /** Lista (responsável: todas; gerente: as que gerencia), network-first. */
  async list(companyId: number): Promise<ApiResponse<TeamInfo[]>> {
    return apiRequest<TeamInfo[]>(teamsPath(companyId), { cache: "network-first" });
  }

  /** Detalhe com gerentes e colaboradores, network-first. */
  async get(companyId: number, teamId: number): Promise<ApiResponse<TeamDetail>> {
    return apiRequest<TeamDetail>(`${teamsPath(companyId)}/${teamId}`, { cache: "network-first" });
  }

  /** Resumo de hoje por equipe (visão de gerente, FR-021), network-first. */
  async overview(companyId: number): Promise<ApiResponse<TeamOverview[]>> {
    return apiRequest<TeamOverview[]>(`${teamsPath(companyId)}/overview`, { cache: "network-first" });
  }

  /** Colaboradores da equipe com a situação de hoje (FR-023), network-first. */
  async collaborators(companyId: number, teamId: number): Promise<ApiResponse<CollaboratorStatus[]>> {
    return apiRequest<CollaboratorStatus[]>(`${teamsPath(companyId)}/${teamId}/collaborators`, {
      cache: "network-first",
    });
  }

  /** Membros ativos sem equipe, com a situação de hoje (só o responsável), network-first. */
  async unassigned(companyId: number): Promise<ApiResponse<CollaboratorStatus[]>> {
    return apiRequest<CollaboratorStatus[]>(`${teamsPath(companyId)}/unassigned/collaborators`, {
      cache: "network-first",
    });
  }

  /** Membros ativos que ainda não são colaboradores da equipe (máx. 50), network-first. */
  async candidates(companyId: number, teamId: number, search?: string | null): Promise<ApiResponse<MemberPick[]>> {
    return apiRequest<MemberPick[]>(`${teamsPath(companyId)}/${teamId}/candidates`, {
      query: { search: search?.trim() || undefined },
      cache: "network-first",
    });
  }

  /** Cria a equipe (só o responsável; 409 se o nome já existe). */
  async create(companyId: number, data: TeamInput): Promise<TeamInfo> {
    return apiFetch<TeamInfo>(teamsPath(companyId), { method: "POST", body: data });
  }

  /** Renomeia a equipe (só o responsável). */
  async rename(companyId: number, teamId: number, data: TeamInput): Promise<TeamInfo> {
    return apiFetch<TeamInfo>(`${teamsPath(companyId)}/${teamId}`, { method: "PUT", body: data });
  }

  /** Exclui a equipe: remove vínculos e revoga convites (só o responsável, FR-009). */
  async delete(companyId: number, teamId: number): Promise<void> {
    await apiFetch<undefined>(`${teamsPath(companyId)}/${teamId}`, { method: "DELETE" });
  }

  /** Inclui colaboradores (1–50); ignora quem já é colaborador; 422 para inativo. */
  async addMembers(companyId: number, teamId: number, data: TeamMembersInput): Promise<TeamDetail> {
    return apiFetch<TeamDetail>(`${teamsPath(companyId)}/${teamId}/members`, { method: "POST", body: data });
  }

  /** Remove o colaborador só desta equipe. */
  async removeMember(companyId: number, teamId: number, memberId: number): Promise<void> {
    await apiFetch<undefined>(`${teamsPath(companyId)}/${teamId}/members/${memberId}`, { method: "DELETE" });
  }

  /** Designa um gerente (só o responsável; 409 se já é gerente). */
  async addManager(companyId: number, teamId: number, data: TeamManagerInput): Promise<TeamDetail> {
    return apiFetch<TeamDetail>(`${teamsPath(companyId)}/${teamId}/managers`, { method: "POST", body: data });
  }

  /** Remove um gerente (só o responsável). */
  async removeManager(companyId: number, teamId: number, memberId: number): Promise<void> {
    await apiFetch<undefined>(`${teamsPath(companyId)}/${teamId}/managers/${memberId}`, { method: "DELETE" });
  }
}

export const teamService = new TeamService();
export default TeamService;
