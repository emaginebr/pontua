import { createContext, useCallback, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import i18n from "../i18n";
import { useCompany } from "../hooks/useCompany";
import { toErrorMessage } from "../Services/apiClient";
import { holidayService } from "../Services/holidayService";
import type { Holiday, HolidayInput, HolidayScope, NationalImportResult } from "../types/holiday";

export interface HolidayContextType {
  // Estado
  /** Feriados do ano carregado em `year` */
  holidays: Holiday[];
  /** Ano da lista em `holidays` (`null` = nada carregado) */
  year: number | null;
  loading: boolean;
  /** Erro da carga da lista */
  error: string | null;
  // Métodos
  /** Carrega os feriados do ano (`GET holidays?year=`) */
  loadYear: (year: number) => Promise<void>;
  /** Cadastra; erros (400, 409, rede) são relançados */
  create: (data: HolidayInput) => Promise<Holiday>;
  /** Só renomeia; erros são relançados */
  rename: (holidayId: number, name: string) => Promise<Holiday>;
  /** Remove; erros são relançados */
  remove: (holidayId: number) => Promise<void>;
  /** Importa os nacionais do ano e recarrega a lista; erros são relançados */
  importNational: (year: number) => Promise<NationalImportResult>;
  clearError: () => void;
}

const HolidayContext = createContext<HolidayContextType | undefined>(undefined);

const yearOf = (date: string): number => Number(date.slice(0, 4));

const SCOPE_ORDER: Record<HolidayScope, number> = { company: 0, region: 1, team: 2 };

/** Ordem da lista (components.md §24.3): data, depois empresa/região/equipe, depois nome. */
export const sortHolidays = (list: Holiday[]): Holiday[] =>
  [...list].sort(
    (a, b) =>
      a.date.localeCompare(b.date) ||
      SCOPE_ORDER[a.scope] - SCOPE_ORDER[b.scope] ||
      a.name.localeCompare(b.name, "pt-BR"),
  );

/**
 * Feriados da empresa ativa (feature 014, skill `react-architecture`). Registrado só nas telas de
 * feriados (não em `main.tsx`): o contexto, o serviço e os textos ficam fora do precache.
 */
export const HolidayProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany } = useCompany();
  const companyId = activeCompany?.companyId ?? null;
  const [holidays, setHolidays] = useState<Holiday[]>([]);
  const [year, setYear] = useState<number | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [trackedCompany, setTrackedCompany] = useState<number | null>(companyId);
  const requestId = useRef(0);
  const yearRef = useRef<number | null>(null);

  if (trackedCompany !== companyId) {
    setTrackedCompany(companyId);
    setHolidays([]);
    setYear(null);
    setError(null);
  }

  const requireCompany = useCallback((): number => {
    if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
    return companyId;
  }, [companyId]);

  const loadYear = useCallback(
    async (target: number): Promise<void> => {
      if (companyId === null) return;
      const id = ++requestId.current;
      setLoading(true);
      setError(null);
      if (yearRef.current !== target) setHolidays([]);
      yearRef.current = target;
      setYear(target);
      try {
        const list = await holidayService.list(companyId, target);
        if (id === requestId.current) setHolidays(sortHolidays(list));
      } catch (err) {
        if (id === requestId.current) setError(toErrorMessage(err));
      } finally {
        if (id === requestId.current) setLoading(false);
      }
    },
    [companyId],
  );

  const create = useCallback(
    async (data: HolidayInput): Promise<Holiday> => {
      const holiday = await holidayService.create(requireCompany(), data);
      setHolidays((previous) =>
        year !== null && yearOf(holiday.date) === year ? sortHolidays([...previous, holiday]) : previous,
      );
      return holiday;
    },
    [requireCompany, year],
  );

  const rename = useCallback(
    async (holidayId: number, name: string): Promise<Holiday> => {
      const holiday = await holidayService.rename(requireCompany(), holidayId, { name });
      setHolidays((previous) =>
        sortHolidays(previous.map((item) => (item.holidayId === holidayId ? holiday : item))),
      );
      return holiday;
    },
    [requireCompany],
  );

  const remove = useCallback(
    async (holidayId: number): Promise<void> => {
      await holidayService.remove(requireCompany(), holidayId);
      setHolidays((previous) => previous.filter((item) => item.holidayId !== holidayId));
    },
    [requireCompany],
  );

  const importNational = useCallback(
    async (target: number): Promise<NationalImportResult> => {
      const result = await holidayService.importNational(requireCompany(), target);
      await loadYear(target);
      return result;
    },
    [requireCompany, loadYear],
  );

  const clearError = useCallback(() => setError(null), []);

  const value = useMemo<HolidayContextType>(
    () => ({ holidays, year, loading, error, loadYear, create, rename, remove, importNational, clearError }),
    [holidays, year, loading, error, loadYear, create, rename, remove, importNational, clearError],
  );

  return <HolidayContext.Provider value={value}>{children}</HolidayContext.Provider>;
};

export default HolidayContext;
