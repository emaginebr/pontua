import type { Region, RegionInput } from "../types/holiday";
import { apiFetch } from "./apiClient";

const regionsPath = (companyId: number): string => `/api/companies/${companyId}/regions`;

/**
 * Regiões da empresa (feature 014, contracts/api.md › Regiões). Gestão só do responsável. Só com
 * conexão e fora do precache: usado pelas telas de feriados/regiões e pelo `TeamFormModal`
 * (lazy, também fora do precache).
 */
class RegionService {
  /** Regiões com as contagens de uso (`GET regions`). */
  async list(companyId: number): Promise<Region[]> {
    return apiFetch<Region[]>(regionsPath(companyId));
  }

  /** Cria (`POST regions`); 409 nome duplicado. */
  async create(companyId: number, data: RegionInput): Promise<Region> {
    return apiFetch<Region>(regionsPath(companyId), { method: "POST", body: data });
  }

  /** Renomeia (`PUT regions/{id}`); 409 nome duplicado. */
  async rename(companyId: number, regionId: number, data: RegionInput): Promise<Region> {
    return apiFetch<Region>(`${regionsPath(companyId)}/${regionId}`, { method: "PUT", body: data });
  }

  /** Exclui (`DELETE regions/{id}`, 204); 409 se usada por equipe ou feriado. */
  async remove(companyId: number, regionId: number): Promise<void> {
    await apiFetch<undefined>(`${regionsPath(companyId)}/${regionId}`, { method: "DELETE" });
  }
}

export const regionService = new RegionService();
export default RegionService;
