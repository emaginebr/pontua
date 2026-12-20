/** Tipos de equipe (API › Teams, feature 003-equipes-gerentes). */
import type { RegionRef } from "./holiday";
import type { PositionRef } from "./position";

/** Referência curta a uma equipe (`MyAccessInfo.managedTeams`, `MemberInfo.teams`). */
export interface TeamRef {
  teamId: number;
  name: string;
}

/** Gerente na lista de equipes. */
export interface TeamManagerRef {
  memberId: number;
  name: string;
}

/** Equipe na lista (`GET .../teams`). */
export interface TeamInfo {
  teamId: number;
  name: string;
  /** Número de colaboradores ativos */
  collaborators: number;
  managers: TeamManagerRef[];
  /** ISO UTC */
  createdAt: string;
  /** Região da equipe (feature 014); ausente em dado antigo do cache */
  region?: RegionRef | null;
}

/** Gerente no detalhe da equipe. */
export interface TeamManagerInfo {
  memberId: number;
  name: string;
  /** ISO UTC */
  assignedAt: string;
  /** Nome de quem designou */
  assignedBy: string | null;
}

/** Colaborador no detalhe da equipe. */
export interface TeamCollaboratorInfo {
  memberId: number;
  name: string;
  /** Cargo vigente hoje (nulo se não houver) */
  position: PositionRef | null;
  /** Também é gerente desta equipe */
  isManager: boolean;
  /** Nomes das outras equipes de que é colaborador */
  otherTeams: string[];
  /** ISO UTC */
  addedAt: string;
  /** Nome de quem incluiu */
  addedBy: string | null;
}

/** Detalhe da equipe com gerentes e colaboradores (`GET .../teams/{teamId}`). */
export interface TeamDetail {
  teamId: number;
  name: string;
  managers: TeamManagerInfo[];
  collaborators: TeamCollaboratorInfo[];
  /** Região da equipe (feature 014); ausente em dado antigo do cache */
  region?: RegionRef | null;
}

/** Membro elegível para inclusão na equipe (`GET .../teams/{teamId}/candidates`). */
export interface MemberPick {
  memberId: number;
  name: string;
  /** Nome do cargo vigente (nulo se não houver) */
  position: string | null;
  /** Nomes das equipes de que já é colaborador */
  teams: string[];
}

/** Resumo de hoje por equipe (`GET .../teams/overview`); `teamId` nulo = "Sem equipe". */
export interface TeamOverview {
  teamId: number | null;
  name: string;
  collaborators: number;
  missingToday: number;
  pendingPunches: number;
  /** Gerentes da equipe (vazio no grupo "Sem equipe") */
  managers: TeamManagerRef[];
}

/** Situação do colaborador hoje. */
export type DaySituation = "working" | "missing" | "complete" | "dayOff" | "noPunch";

/** Colaborador com a situação de hoje (`GET .../teams/{teamId}/collaborators`). */
export interface CollaboratorStatus {
  memberId: number;
  name: string;
  /** Nome do cargo vigente (nulo se não houver) */
  position: string | null;
  /** O cargo vigente hoje registra ponto */
  recordsPunches: boolean;
  daySituation: DaySituation;
  pendingPunches: number;
  /**
   * Dias com pendência (sem marcação, incompleto ou aguardando aprovação) nos 30 dias até ontem
   * (feature 011, R-07). Dado antigo do cache offline pode não trazer o campo: as comparações
   * `> 0` tratam a ausência como 0.
   */
  pendingDays: number;
  /** É gerente desta equipe */
  isManager: boolean;
  punchesToday: number;
}

/** `POST .../teams` e `PUT .../teams/{teamId}` */
export interface TeamInput {
  name: string;
  /**
   * Só no `PUT` (feature 014): região da equipe ou `null` para tirar. Ausente = não muda.
   */
  regionId?: number | null;
}

/** `POST .../teams/{teamId}/members` (1–50 membros) */
export interface TeamMembersInput {
  memberIds: number[];
}

/** `POST .../teams/{teamId}/managers` */
export interface TeamManagerInput {
  memberId: number;
}
