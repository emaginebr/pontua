import { createContext, useCallback, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import i18n from "../i18n";
import { useCompany } from "../hooks/useCompany";
import { toErrorMessage } from "../Services/apiClient";
import { positionService } from "../Services/positionService";
import type { PositionInfo, PositionInput, PositionStatusFilter } from "../types/position";
import type { PositionScheduleInput, ScheduleInfo } from "../types/schedule";
import { sortPositions } from "../utils/position";

/** Listas já carregadas na empresa ativa, por situação. */
export type PositionListsLoaded = Record<PositionStatusFilter, boolean>;

const NOT_LOADED: PositionListsLoaded = { active: false, archived: false, all: false };

export interface PositionContextType {
  // Estado
  /** Cargos **ativos** (padrão; escolha de cargo em convites e trocas de cargo) */
  positions: PositionInfo[];
  /** Cargos arquivados (aba "Arquivados" de `/company/positions`) */
  archivedPositions: PositionInfo[];
  /** Ativos e arquivados (filtros por cargo do histórico — Aprovações e Membros) */
  allPositions: PositionInfo[];
  /** Quais listas já foram carregadas ao menos uma vez nesta empresa */
  loaded: PositionListsLoaded;
  /** Cargo aberto no editor (com histórico de versões) */
  selected: PositionInfo | null;
  loading: boolean;
  error: string | null;
  stale: boolean;
  fetchedAt: string | null;
  // Métodos
  /** Carrega a lista da situação (padrão `active`) */
  load: (status?: PositionStatusFilter) => Promise<void>;
  get: (positionId: number) => Promise<PositionInfo>;
  create: (data: PositionInput) => Promise<PositionInfo>;
  rename: (positionId: number, name: string) => Promise<PositionInfo>;
  /** Nova versão: jornada com horário ou `{ recordsPunches: false, effectiveFrom }` (feature 003) */
  saveSchedule: (positionId: number, schedule: PositionScheduleInput) => Promise<ScheduleInfo>;
  remove: (positionId: number) => Promise<void>;
  /** Arquiva (sai das listas de ativos; a tela recarrega o que mostra) */
  archive: (positionId: number) => Promise<void>;
  /** Desarquiva (sai da lista de arquivados; 422 `plan_limit_positions` sem vaga) */
  unarchive: (positionId: number) => Promise<void>;
  clearError: () => void;
}

const PositionContext = createContext<PositionContextType | undefined>(undefined);

/**
 * Cargos e jornadas da empresa ativa (US3, skill `react-architecture`). Adendo de cargos da 004:
 * listas por situação (`active`/`archived`/`all`), arquivar e desarquivar.
 */
export const PositionProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany } = useCompany();
  const companyId = activeCompany?.companyId ?? null;
  const [positions, setPositions] = useState<PositionInfo[]>([]);
  const [archivedPositions, setArchivedPositions] = useState<PositionInfo[]>([]);
  const [allPositions, setAllPositions] = useState<PositionInfo[]>([]);
  const [loaded, setLoaded] = useState<PositionListsLoaded>(NOT_LOADED);
  const [selected, setSelected] = useState<PositionInfo | null>(null);
  /** Cargas em andamento (listas podem carregar em paralelo) */
  const [pending, setPending] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [stale, setStale] = useState(false);
  const [fetchedAt, setFetchedAt] = useState<string | null>(null);
  const [trackedCompany, setTrackedCompany] = useState<number | null>(companyId);
  const companyIdRef = useRef(companyId);
  companyIdRef.current = companyId;

  // Troca de empresa: descarta os cargos da anterior
  if (trackedCompany !== companyId) {
    setTrackedCompany(companyId);
    setPositions([]);
    setArchivedPositions([]);
    setAllPositions([]);
    setLoaded(NOT_LOADED);
    setSelected(null);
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

  const load = useCallback(
    async (status: PositionStatusFilter = "active"): Promise<void> => {
      if (companyId === null) return;
      try {
        setPending((value) => value + 1);
        setError(null);
        const result = await positionService.list(companyId, status);
        if (companyIdRef.current !== companyId) return;
        if (status === "active") setPositions(result.data);
        else if (status === "archived") setArchivedPositions(result.data);
        else setAllPositions(result.data);
        setLoaded((prev) => (prev[status] ? prev : { ...prev, [status]: true }));
        setStale(result.stale);
        setFetchedAt(result.fetchedAt);
      } catch (err) {
        if (companyIdRef.current === companyId) setError(toErrorMessage(err));
      } finally {
        setPending((value) => Math.max(0, value - 1));
      }
    },
    [companyId],
  );

  const get = useCallback(
    async (positionId: number): Promise<PositionInfo> => {
      try {
        const id = requireCompany();
        setPending((value) => value + 1);
        setError(null);
        const result = await positionService.get(id, positionId);
        setSelected(result.data);
        setStale(result.stale);
        setFetchedAt(result.fetchedAt);
        return result.data;
      } catch (err) {
        return handleError(err);
      } finally {
        setPending((value) => Math.max(0, value - 1));
      }
    },
    [requireCompany, handleError],
  );

  const create = useCallback(
    async (data: PositionInput): Promise<PositionInfo> => {
      try {
        const id = requireCompany();
        setError(null);
        const created = await positionService.create(id, data);
        setPositions((prev) => sortPositions([...prev, created]));
        return created;
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const rename = useCallback(
    async (positionId: number, name: string): Promise<PositionInfo> => {
      try {
        const id = requireCompany();
        setError(null);
        const updated = await positionService.rename(id, positionId, { name });
        setPositions((prev) => prev.map((item) => (item.positionId === positionId ? { ...item, ...updated } : item)));
        setSelected((prev) => (prev?.positionId === positionId ? { ...prev, name: updated.name } : prev));
        return updated;
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const saveSchedule = useCallback(
    async (positionId: number, schedule: PositionScheduleInput): Promise<ScheduleInfo> => {
      try {
        const id = requireCompany();
        setError(null);
        return await positionService.saveSchedule(id, positionId, schedule);
      } catch (err) {
        return handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const remove = useCallback(
    async (positionId: number): Promise<void> => {
      try {
        const id = requireCompany();
        setError(null);
        await positionService.remove(id, positionId);
        const keep = (item: PositionInfo) => item.positionId !== positionId;
        setPositions((prev) => prev.filter(keep));
        setArchivedPositions((prev) => prev.filter(keep));
        setAllPositions((prev) => prev.filter(keep));
        setSelected((prev) => (prev?.positionId === positionId ? null : prev));
      } catch (err) {
        handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const archive = useCallback(
    async (positionId: number): Promise<void> => {
      try {
        const id = requireCompany();
        setError(null);
        await positionService.archive(id, positionId);
        setPositions((prev) => prev.filter((item) => item.positionId !== positionId));
      } catch (err) {
        handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const unarchive = useCallback(
    async (positionId: number): Promise<void> => {
      try {
        const id = requireCompany();
        setError(null);
        await positionService.unarchive(id, positionId);
        setArchivedPositions((prev) => prev.filter((item) => item.positionId !== positionId));
      } catch (err) {
        handleError(err);
      }
    },
    [requireCompany, handleError],
  );

  const clearError = useCallback(() => setError(null), []);

  const loading = pending > 0;

  const value = useMemo<PositionContextType>(
    () => ({
      positions,
      archivedPositions,
      allPositions,
      loaded,
      selected,
      loading,
      error,
      stale,
      fetchedAt,
      load,
      get,
      create,
      rename,
      saveSchedule,
      remove,
      archive,
      unarchive,
      clearError,
    }),
    [
      positions,
      archivedPositions,
      allPositions,
      loaded,
      selected,
      loading,
      error,
      stale,
      fetchedAt,
      load,
      get,
      create,
      rename,
      saveSchedule,
      remove,
      archive,
      unarchive,
      clearError,
    ],
  );

  return <PositionContext.Provider value={value}>{children}</PositionContext.Provider>;
};

export default PositionContext;
