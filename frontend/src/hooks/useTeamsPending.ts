import { useMemo } from "react";
import { useRole } from "./useRole";
import { useTeam } from "./useTeam";

/**
 * Total de pendências das equipes (qualquer data): a mesma soma de `pendingPunches` que o
 * contador da aba "Equipes" (components.md §12.2) e da navegação usam, para que os dois mostrem o
 * mesmo número (REVIEW T065, A-2). Vem do resumo das equipes; o gerente de uma equipe só (que não
 * carrega o resumo) usa os colaboradores da própria equipe. Desconta as análises feitas depois da
 * carga. `undefined` enquanto nenhum dos dois está carregado (quem chama usa outra fonte ou oculta
 * o contador).
 */
export const useTeamsPending = (): number | undefined => {
  const { isOwner, managedTeams, hasTeamsView } = useRole();
  const { overview, collaborators, collaboratorsTeamId, reviewedSinceOverview, reviewedSinceCollaborators } = useTeam();
  const singleTeamId = !isOwner && managedTeams.length === 1 ? (managedTeams[0]?.teamId ?? null) : null;

  return useMemo(() => {
    if (!hasTeamsView) return undefined;
    if (overview.length > 0) {
      const total = overview.reduce((sum, item) => sum + item.pendingPunches, 0);
      return Math.max(0, total - reviewedSinceOverview);
    }
    if (singleTeamId !== null && collaboratorsTeamId === singleTeamId) {
      const total = collaborators.reduce((sum, item) => sum + item.pendingPunches, 0);
      return Math.max(0, total - reviewedSinceCollaborators);
    }
    return undefined;
  }, [
    hasTeamsView,
    overview,
    collaborators,
    collaboratorsTeamId,
    singleTeamId,
    reviewedSinceOverview,
    reviewedSinceCollaborators,
  ]);
};

export default useTeamsPending;
