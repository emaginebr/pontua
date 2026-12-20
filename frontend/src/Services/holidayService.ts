import "../i18n/feriados";
import type { Holiday, HolidayInput, HolidayRenameInput, NationalImportResult } from "../types/holiday";
import { apiFetch } from "./apiClient";

const holidaysPath = (companyId: number): string => `/api/companies/${companyId}/holidays`;

/**
 * Feriados da empresa (feature 014, specs/014-feriados-empresa/contracts/api.md). Gestão só do
 * responsável (403 para os demais). Só com conexão e fora do precache (`vite.config.ts`,
 * `ONLINE_ONLY_PAGES`): nada vai para o cache offline.
 */
class HolidayService {
  /** Feriados do ano, ordenados por data (`GET holidays?year=`). */
  async list(companyId: number, year: number): Promise<Holiday[]> {
    return apiFetch<Holiday[]>(holidaysPath(companyId), { query: { year } });
  }

  /** Cadastra (`POST holidays`); 400 por campo, 409 mesma data e abrangência. */
  async create(companyId: number, data: HolidayInput): Promise<Holiday> {
    return apiFetch<Holiday>(holidaysPath(companyId), { method: "POST", body: data });
  }

  /** Só renomeia (`PUT holidays/{id}`). */
  async rename(companyId: number, holidayId: number, data: HolidayRenameInput): Promise<Holiday> {
    return apiFetch<Holiday>(`${holidaysPath(companyId)}/${holidayId}`, { method: "PUT", body: data });
  }

  /** Remove (`DELETE holidays/{id}`, 204). */
  async remove(companyId: number, holidayId: number): Promise<void> {
    await apiFetch<undefined>(`${holidaysPath(companyId)}/${holidayId}`, { method: "DELETE" });
  }

  /** Importa os nacionais do ano (idempotente). */
  async importNational(companyId: number, year: number): Promise<NationalImportResult> {
    return apiFetch<NationalImportResult>(`${holidaysPath(companyId)}/national`, { method: "POST", query: { year } });
  }
}

export const holidayService = new HolidayService();
export default HolidayService;
