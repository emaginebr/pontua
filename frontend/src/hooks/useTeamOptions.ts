import { useEffect, useMemo } from "react";
import type { TeamRef } from "../types/team";
import { useRole } from "./useRole";
import { useTeam } from "./useTeam";

/**
 * Equipes para filtros e seleção ("Equipe"): o responsável vê todas (`GET .../teams`, carregada
 * quando `enabled`); o gerente, as que gerencia (`myAccess.managedTeams`, sem requisição).
 */
export const useTeamOptions = (enabled = true): TeamRef[] => {
  const { isOwner, managedTeams } = useRole();
  const { teams, load } = useTeam();

  useEffect(() => {
    if (enabled && isOwner) void load();
  }, [enabled, isOwner, load]);

  return useMemo(
    () => (isOwner ? teams.map((team) => ({ teamId: team.teamId, name: team.name })) : managedTeams),
    [isOwner, teams, managedTeams],
  );
};

export default useTeamOptions;
