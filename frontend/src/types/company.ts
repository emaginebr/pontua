/** Tipos de empresa (API › Companies). */
import type { CompanyPlanSummary } from "./plan";
import type { TeamRef } from "./team";

/** Empresa na lista do usuário e resultado do aceite de convite. */
export interface CompanySummary {
  companyId: number;
  name: string;
  isOwner: boolean;
  /** Gerente de ao menos uma equipe */
  managesTeams: boolean;
  memberId: number;
  /** Cargo vigente hoje (nulo se não houver) */
  positionName: string | null;
}

/** Responsável pela empresa. */
export interface CompanyOwnerInfo {
  memberId: number;
  userId: number;
  name: string;
}

/** Acesso do usuário chamador na empresa. */
export interface MyAccessInfo {
  memberId: number;
  isOwner: boolean;
  /** Equipes que o chamador gerencia */
  managedTeams: TeamRef[];
  /** Equipes de que o chamador é colaborador */
  teamIds: number[];
  /** O cargo vigente hoje registra ponto */
  recordsPunchesToday: boolean;
  /** Aviso de migração gestor → equipes pendente (só para o responsável) */
  teamsMigrationNotice: boolean;
}

/** Dados da empresa com o responsável e o acesso do chamador. */
export interface CompanyInfo {
  companyId: number;
  name: string;
  /** CNPJ/CPF só dígitos */
  document: string | null;
  /** ID IANA do fuso (ex.: `America/Sao_Paulo`) */
  timeZone: string;
  /** Limite retroativo das marcações manuais, em dias */
  manualRetroDays: number;
  owner: CompanyOwnerInfo;
  myAccess: MyAccessInfo;
  /**
   * Resumo do plano (feature 004; sempre presente na API). Dados guardados offline antes da 004
   * podem não ter o campo: leia com `planOf(company)`.
   */
  plan: CompanyPlanSummary;
  createdAt: string;
}

/** `POST /api/companies` */
export interface CompanyInput {
  name: string;
  document?: string | null;
  timeZone?: string | null;
}

/** `PUT /api/companies/{id}` (só o responsável) */
export interface CompanyUpdateInput {
  name: string;
  document?: string | null;
  timeZone: string;
  /** 1–365 */
  manualRetroDays: number;
}

/** `POST /api/companies/{id}/transfer-ownership` */
export interface TransferOwnershipInput {
  memberId: number;
}

/** Empresa ativa guardada em `localStorage` (`pontua:company`, research R-05). */
export interface StoredActiveCompany {
  userId: number;
  companyId: number;
}
