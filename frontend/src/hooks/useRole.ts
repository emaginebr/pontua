import { useMemo } from "react";
import type { TeamRef } from "../types/team";
import { useCompany } from "./useCompany";

export type RoleKey = "owner" | "manager" | "member";

/** Papel do usuário na empresa ativa (feature 003, research R-09). */
export interface RoleInfo {
  /** Responsável pela empresa */
  isOwner: boolean;
  /** Equipes que o usuário gerencia */
  managedTeams: TeamRef[];
  /** Equipes de que o usuário é colaborador */
  teamIds: number[];
  /** O cargo vigente hoje registra ponto (mostra o relógio) */
  hasClock: boolean;
  /** Vê a visão de equipes (responsável ou gerente de ao menos uma equipe) */
  hasTeamsView: boolean;
  /** Pode supervisionar: aprovações, membros e equipes (= `hasTeamsView`) */
  canSupervise: boolean;
  /** Papel principal para rótulos (Responsável, Gerente, Membro) */
  role: RoleKey;
}

const NO_TEAMS: TeamRef[] = [];
const NO_IDS: number[] = [];

/** Papel do usuário na empresa ativa: `myAccess` da empresa, com a linha da lista como reserva. */
export const useRole = (): RoleInfo => {
  const { activeCompany, activeSummary } = useCompany();
  return useMemo(() => {
    const access = activeCompany?.myAccess ?? null;
    const isOwner = access?.isOwner ?? activeSummary?.isOwner ?? false;
    const managedTeams = access?.managedTeams ?? NO_TEAMS;
    const managesTeams = access ? managedTeams.length > 0 : (activeSummary?.managesTeams ?? false);
    const hasTeamsView = isOwner || managesTeams;
    const role: RoleKey = isOwner ? "owner" : managesTeams ? "manager" : "member";
    return {
      isOwner,
      managedTeams,
      teamIds: access?.teamIds ?? NO_IDS,
      // Sem `myAccess` (ainda carregando) assume que registra ponto: o servidor recusa se não
      hasClock: access?.recordsPunchesToday ?? true,
      hasTeamsView,
      canSupervise: hasTeamsView,
      role,
    };
  }, [activeCompany, activeSummary]);
};

export default useRole;
