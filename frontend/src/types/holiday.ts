/** Tipos de feriados e regiões (feature 014, specs/014-feriados-empresa/contracts/api.md). */

/** Abrangência do feriado. */
export type HolidayScope = "company" | "region" | "team";

/** Região ou equipe do feriado (`{ id, name }` no contrato). */
export interface HolidayTargetRef {
  id: number;
  name: string;
}

/** Feriado na lista do ano (`GET .../holidays?year=`). */
export interface Holiday {
  holidayId: number;
  /** Dia local da empresa (`yyyy-MM-dd`) */
  date: string;
  name: string;
  scope: HolidayScope;
  /** Veio da importação dos nacionais */
  national: boolean;
  /** Só quando `scope = "region"` */
  region: HolidayTargetRef | null;
  /** Só quando `scope = "team"` */
  team: HolidayTargetRef | null;
}

/** Cadastro de feriado (`POST .../holidays`). */
export interface HolidayInput {
  date: string;
  /** 1–80 caracteres, sem espaços nas pontas */
  name: string;
  scope: HolidayScope;
  /** Obrigatório (e só aceito) com `scope = "region"` */
  regionId?: number | null;
  /** Obrigatório (e só aceito) com `scope = "team"` */
  teamId?: number | null;
}

/** Renomear feriado (`PUT .../holidays/{holidayId}`; data e abrangência não mudam). */
export interface HolidayRenameInput {
  name: string;
}

/** Resultado de `POST .../holidays/national?year=`. */
export interface NationalImportResult {
  added: number;
  skipped: number;
}

/** Feriado que vale para o membro no dia (`DayRecord.holiday`). */
export interface DayHoliday {
  name: string;
  scope: HolidayScope;
}

/** Região na lista (`GET .../regions`). */
export interface Region {
  regionId: number;
  name: string;
  teamCount: number;
  holidayCount: number;
}

/** Referência curta à região da equipe (`TeamInfo.region`, `TeamDetail.region`). */
export interface RegionRef {
  regionId: number;
  name: string;
}

/** Criar/renomear região (`POST`/`PUT .../regions`). */
export interface RegionInput {
  name: string;
}
