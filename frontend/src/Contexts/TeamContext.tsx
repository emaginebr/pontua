import { createContext, useCallback, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import i18n from "../i18n";
import { useApprovals } from "../hooks/useApprovals";
import { useCompany } from "../hooks/useCompany";
import { useHistory } from "../hooks/useHistory";
import { toErrorMessage } from "../Services/apiClient";
import { teamService } from "../Services/teamService";
import type { CollaboratorStatus, MemberPick, TeamDetail, TeamInfo, TeamInput, TeamOverview } from "../types/team";

export interface TeamContextType {
  // Estado
  /** Equipes visíveis ao chamador (responsável: todas; gerente: as que gerencia) */
  teams: TeamInfo[];
  /** Equipe aberta no detalhe (gerentes e colaboradores) */
  selected: TeamDetail | null;
  /** Resumo de hoje por equipe (visão de gerente) */
  overview: TeamOverview[];
  /** Colaboradores com a situação de hoje da equipe carregada em `collaboratorsTeamId` */
  collaborators: CollaboratorStatus[];
  /** Equipe dos `collaborators` (`null` = "Sem equipe") */
  collaboratorsTeamId: number | null;
  /**
   * Marcações aprovadas ou rejeitadas (painel de Aprovações ou pontos do colaborador) depois da
   * última carga de `overview` / `collaborators`: o total de pendências desconta essas análises
   * até a próxima carga (REVIEW T065, A-2)
   */
  reviewedSinceOverview: number;
  reviewedSinceCollaborators: number;
  loading: boolean;
  error: string | null;
  stale: boolean;
  fetchedAt: string | null;
  // Métodos
  load: () => Promise<void>;
  /** Carrega o detalhe e guarda em `selected` */
  get: (teamId: number) => Promise<TeamDetail>;
  loadOverview: () => Promise<void>;
  /** Carrega os colaboradores de hoje; `null` = membros sem equipe (só o responsável) */
  loadCollaborators: (teamId: number | null) => Promise<void>;
  /** Busca membros que podem ser incluídos na equipe (não altera o estado) */
  searchCandidates: (teamId: number, search?: string | null) => Promise<MemberPick[]>;
  create: (data: TeamInput) => Promise<TeamInfo>;
  rename: (teamId: number, data: TeamInput) => Promise<TeamInfo>;
  remove: (teamId: number) => Promise<void>;
  addMembers: (teamId: number, memberIds: number[]) => Promise<TeamDetail>;
  removeMember: (teamId: number, memberId: number) => Promise<void>;
  addManager: (teamId: number, memberId: number) => Promise<TeamDetail>;
  removeManager: (teamId: number, memberId: number) => Promise<void>;
  clearError: () => void;
}

const TeamContext = createContext<TeamContextType | undefined>(undefined);

const byName = (a: { name: string }, b: { name: string }): number => a.name.localeCompare(b.name, "pt-BR");

/** Equipes da empresa ativa: lista, detalhe, visão de gerente e gestão (feature 003). */
export const TeamProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany } = useCompany();
  const companyId = activeCompany?.companyId ?? null;
  const [teams, setTeams] = useState<TeamInfo[]>([]);
  const [selected, setSelected] = useState<TeamDetail | null>(null);
  const [overview, setOverview] = useState<TeamOverview[]>([]);
  const [collaborators, setCollaborators] = useState<CollaboratorStatus[]>([]);
  const [collaboratorsTeamId, setCollaboratorsTeamId] = useState<number | null>(null);
  // Análises concluídas na sessão; a base de cada carga é o valor no momento da resposta
  const { reviewedCount: approvalsReviewed } = useApprovals();
  const { reviewedCount: historyReviewed } = useHistory();
  const reviewed = approvalsReviewed + historyReviewed;
  const reviewedRef = useRef(reviewed);
  reviewedRef.current = reviewed;
  const [overviewBaseline, setOverviewBaseline] = useState(0);
  const [collaboratorsBaseline, setCollaboratorsBaseline] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [stale, setStale] = useState(false);
  const [fetchedAt, setFetchedAt] = useState<string | null>(null);
  const [trackedCompany, setTrackedCompany] = useState<number | null>(companyId);
  const listRequestId = useRef(0);
  const detailRequestId = useRef(0);
  const overviewRequestId = useRef(0);
  const collaboratorsRequestId = useRef(0);

  if (trackedCompany !== companyId) {
    setTrackedCompany(companyId);
    setTeams([]);
    setSelected(null);
    setOverview([]);
    setCollaborators([]);
    setCollaboratorsTeamId(null);
    setOverviewBaseline(0);
    setCollaboratorsBaseline(0);
    setError(null);
    setStale(false);
    setFetchedAt(null);
  }

  const handleError = useCallback((err: unknown): never => {
    setError(toErrorMessage(err));
    throw err;
  }, []);

  const requireCompany = useCallback((): number => {
    if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
    return companyId;
  }, [companyId]);

  /** Aplica o detalhe devolvido por uma ação na lista (nome e contagens) e no detalhe aberto. */
  const applyDetail = useCallback((detail: TeamDetail) => {
    setSelected((previous) => (previous?.teamId === detail.teamId ? detail : previous));
    setTeams((previous) =>
      previous.map(
        (item): TeamInfo =>
          item.teamId === detail.teamId
            ? {
                ...item,
                name: detail.name,
                collaborators: detail.collaborators.length,
                managers: detail.managers.map((manager) => ({ memberId: manager.memberId, name: manager.name })),
              }
            : item,
      ),
    );
  }, []);

  const load = useCallback(async (): Promise<void> => {
    if (companyId === null) return;
    const ticket = ++listRequestId.current;
    try {
      setLoading(true);
      setError(null);
      const result = await teamService.list(companyId);
      if (ticket !== listRequestId.current) return;
      setTeams(result.data);
      setStale(result.stale);
      setFetchedAt(result.fetchedAt);
    } catch (err) {
      if (ticket === listRequestId.current) setError(toErrorMessage(err));
    } finally {
      if (ticket === listRequestId.current) setLoading(false);
    }
  }, [companyId]);

  const get = useCallback(
    async (teamId: number): Promise<TeamDetail> => {
      const ticket = ++detailRequestId.current;
      try {
        const id = requireCompany();
        setError(null);
        const result = await teamService.get(id, teamId);
        if (ticket === detailRequestId.current) {
          setSelected(result.data);
          setStale(result.stale);
          setFetchedAt(result.fetchedAt);
        }
        return result.data;
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const loadOverview = useCallback(async (): Promise<void> => {
    if (companyId === null) return;
    const ticket = ++overviewRequestId.current;
    try {
      setLoading(true);
      setError(null);
      const result = await teamService.overview(companyId);
      if (ticket !== overviewRequestId.current) return;
      setOverview(result.data);
      setOverviewBaseline(reviewedRef.current);
      setStale(result.stale);
      setFetchedAt(result.fetchedAt);
    } catch (err) {
      if (ticket === overviewRequestId.current) setError(toErrorMessage(err));
    } finally {
      if (ticket === overviewRequestId.current) setLoading(false);
    }
  }, [companyId]);

  const loadCollaborators = useCallback(
    async (teamId: number | null): Promise<void> => {
      if (companyId === null) return;
      const ticket = ++collaboratorsRequestId.current;
      try {
        setLoading(true);
        setError(null);
        const result =
          teamId === null
            ? await teamService.unassigned(companyId)
            : await teamService.collaborators(companyId, teamId);
        if (ticket !== collaboratorsRequestId.current) return;
        setCollaborators(result.data);
        setCollaboratorsTeamId(teamId);
        setCollaboratorsBaseline(reviewedRef.current);
        setStale(result.stale);
        setFetchedAt(result.fetchedAt);
      } catch (err) {
        if (ticket === collaboratorsRequestId.current) setError(toErrorMessage(err));
      } finally {
        if (ticket === collaboratorsRequestId.current) setLoading(false);
      }
    },
    [companyId],
  );

  const searchCandidates = useCallback(
    async (teamId: number, search?: string | null): Promise<MemberPick[]> => {
      const result = await teamService.candidates(requireCompany(), teamId, search);
      return result.data;
    },
    [requireCompany],
  );

  const create = useCallback(
    async (data: TeamInput): Promise<TeamInfo> => {
      try {
        setError(null);
        const team = await teamService.create(requireCompany(), data);
        setTeams((previous) => [...previous, team].sort(byName));
        return team;
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const rename = useCallback(
    async (teamId: number, data: TeamInput): Promise<TeamInfo> => {
      try {
        setError(null);
        const team = await teamService.rename(requireCompany(), teamId, data);
        setTeams((previous) => previous.map((item) => (item.teamId === teamId ? team : item)).sort(byName));
        setSelected((previous) =>
          previous?.teamId === teamId
            ? { ...previous, name: team.name, region: team.region !== undefined ? team.region : previous.region }
            : previous,
        );
        return team;
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const remove = useCallback(
    async (teamId: number): Promise<void> => {
      try {
        setError(null);
        await teamService.delete(requireCompany(), teamId);
        setTeams((previous) => previous.filter((item) => item.teamId !== teamId));
        setOverview((previous) => previous.filter((item) => item.teamId !== teamId));
        setSelected((previous) => (previous?.teamId === teamId ? null : previous));
      } catch (err) {
        handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const addMembers = useCallback(
    async (teamId: number, memberIds: number[]): Promise<TeamDetail> => {
      try {
        setError(null);
        const detail = await teamService.addMembers(requireCompany(), teamId, { memberIds });
        applyDetail(detail);
        return detail;
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, applyDetail, handleError],
  );

  /** Recarrega o detalhe depois de uma ação 204 (falha na recarga não desfaz a ação). */
  const refreshDetail = useCallback(
    async (teamId: number): Promise<void> => {
      try {
        const detail = await get(teamId);
        applyDetail(detail);
      } catch {
        // A ação foi feita; o detalhe atualiza na próxima abertura
      }
    },
    [get, applyDetail],
  );

  const removeMember = useCallback(
    async (teamId: number, memberId: number): Promise<void> => {
      try {
        setError(null);
        await teamService.removeMember(requireCompany(), teamId, memberId);
        setCollaborators((previous) =>
          collaboratorsTeamId === teamId ? previous.filter((item) => item.memberId !== memberId) : previous,
        );
        await refreshDetail(teamId);
      } catch (err) {
        handleError(err);
      }
    },
    [requireCompany, collaboratorsTeamId, refreshDetail, handleError],
  );

  const addManager = useCallback(
    async (teamId: number, memberId: number): Promise<TeamDetail> => {
      try {
        setError(null);
        const detail = await teamService.addManager(requireCompany(), teamId, { memberId });
        applyDetail(detail);
        return detail;
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, applyDetail, handleError],
  );

  const removeManager = useCallback(
    async (teamId: number, memberId: number): Promise<void> => {
      try {
        setError(null);
        await teamService.removeManager(requireCompany(), teamId, memberId);
        await refreshDetail(teamId);
      } catch (err) {
        handleError(err);
      }
    },
    [requireCompany, refreshDetail, handleError],
  );

  const clearError = useCallback(() => setError(null), []);

  const reviewedSinceOverview = Math.max(0, reviewed - overviewBaseline);
  const reviewedSinceCollaborators = Math.max(0, reviewed - collaboratorsBaseline);

  const value = useMemo<TeamContextType>(
    () => ({
      teams,
      selected,
      overview,
      collaborators,
      collaboratorsTeamId,
      reviewedSinceOverview,
      reviewedSinceCollaborators,
      loading,
      error,
      stale,
      fetchedAt,
      load,
      get,
      loadOverview,
      loadCollaborators,
      searchCandidates,
      create,
      rename,
      remove,
      addMembers,
      removeMember,
      addManager,
      removeManager,
      clearError,
    }),
    [
      teams,
      selected,
      overview,
      collaborators,
      collaboratorsTeamId,
      reviewedSinceOverview,
      reviewedSinceCollaborators,
      loading,
      error,
      stale,
      fetchedAt,
      load,
      get,
      loadOverview,
      loadCollaborators,
      searchCandidates,
      create,
      rename,
      remove,
      addMembers,
      removeMember,
      addManager,
      removeManager,
      clearError,
    ],
  );

  return <TeamContext.Provider value={value}>{children}</TeamContext.Provider>;
};

export default TeamContext;
