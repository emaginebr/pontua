import { createContext, useCallback, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import i18n from "../i18n";
import { useCompany } from "../hooks/useCompany";
import { toErrorMessage } from "../Services/apiClient";
import { regionService } from "../Services/regionService";
import type { Region } from "../types/holiday";

export interface RegionContextType {
  // Estado
  /** Regiões da empresa ativa, em ordem alfabética */
  regions: Region[];
  /** A primeira carga terminou (distingue "nenhuma região" de "não carregado") */
  loaded: boolean;
  loading: boolean;
  /** Erro da carga da lista */
  error: string | null;
  // Métodos
  /** Carrega a lista (`GET regions`) */
  load: () => Promise<void>;
  /** Cria; erros (400, 409, rede) são relançados */
  create: (name: string) => Promise<Region>;
  /** Renomeia; erros são relançados */
  rename: (regionId: number, name: string) => Promise<Region>;
  /** Exclui; erros (409 em uso) são relançados */
  remove: (regionId: number) => Promise<void>;
  clearError: () => void;
}

const RegionContext = createContext<RegionContextType | undefined>(undefined);

const byName = (a: Region, b: Region): number => a.name.localeCompare(b.name, "pt-BR");

/**
 * Regiões da empresa ativa (feature 014, skill `react-architecture`). Registrado só onde é usado
 * (telas de feriados/regiões e `TeamFormModal`), não em `main.tsx`: fica fora do precache.
 */
export const RegionProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany } = useCompany();
  const companyId = activeCompany?.companyId ?? null;
  const [regions, setRegions] = useState<Region[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [trackedCompany, setTrackedCompany] = useState<number | null>(companyId);
  const requestId = useRef(0);

  if (trackedCompany !== companyId) {
    setTrackedCompany(companyId);
    setRegions([]);
    setLoaded(false);
    setError(null);
  }

  const requireCompany = useCallback((): number => {
    if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
    return companyId;
  }, [companyId]);

  const load = useCallback(async (): Promise<void> => {
    if (companyId === null) return;
    const id = ++requestId.current;
    setLoading(true);
    setError(null);
    try {
      const list = await regionService.list(companyId);
      if (id === requestId.current) {
        setRegions([...list].sort(byName));
        setLoaded(true);
      }
    } catch (err) {
      if (id === requestId.current) setError(toErrorMessage(err));
    } finally {
      if (id === requestId.current) setLoading(false);
    }
  }, [companyId]);

  const create = useCallback(
    async (name: string): Promise<Region> => {
      const region = await regionService.create(requireCompany(), { name });
      setRegions((previous) => [...previous, region].sort(byName));
      return region;
    },
    [requireCompany],
  );

  const rename = useCallback(
    async (regionId: number, name: string): Promise<Region> => {
      const region = await regionService.rename(requireCompany(), regionId, { name });
      setRegions((previous) => previous.map((item) => (item.regionId === regionId ? region : item)).sort(byName));
      return region;
    },
    [requireCompany],
  );

  const remove = useCallback(
    async (regionId: number): Promise<void> => {
      await regionService.remove(requireCompany(), regionId);
      setRegions((previous) => previous.filter((item) => item.regionId !== regionId));
    },
    [requireCompany],
  );

  const clearError = useCallback(() => setError(null), []);

  const value = useMemo<RegionContextType>(
    () => ({ regions, loaded, loading, error, load, create, rename, remove, clearError }),
    [regions, loaded, loading, error, load, create, rename, remove, clearError],
  );

  return <RegionContext.Provider value={value}>{children}</RegionContext.Provider>;
};

export default RegionContext;
