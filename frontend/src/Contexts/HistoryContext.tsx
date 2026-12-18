import { createContext, useCallback, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import i18n from "../i18n";
import { useCompany } from "../hooks/useCompany";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import { approvalService } from "../Services/approvalService";
import { loadJustificationService } from "../Services/loadJustificationService";
import { punchService } from "../Services/punchService";
import { summaryService } from "../Services/summaryService";
import type { DateRangeQuery } from "../types/common";
import type { DayJustification, DayJustificationInput } from "../types/justification";
import type { DayRecord, ManualPunchInput, PunchDayFilter, PunchInfo, PunchStatus } from "../types/punch";
import type { HoursSummary } from "../types/summary";

/** Status da API quando outra pessoa já analisou a marcação. */
const ALREADY_REVIEWED_STATUS = 409;

export type HistoryReviewDecision = "approve" | "reject";

export interface HistoryContextType {
  // Estado
  /** Dias do período (todos, inclusive sem marcação), na ordem da API */
  days: DayRecord[];
  summary: HoursSummary | null;
  /** Membro cujo histórico está carregado (`null` = o próprio usuário) */
  memberId: number | null;
  /** Filtro dos dias carregados (`all`, `pending` ou `manual`) */
  filter: PunchDayFilter;
  loading: boolean;
  error: string | null;
  /** Dados vindos do cache local por falta de conexão */
  stale: boolean;
  fetchedAt: string | null;
  /** Marcações com aprovação/rejeição em andamento */
  reviewing: number[];
  /**
   * Análises concluídas com sucesso nesta sessão (na empresa ativa), para descontar do resumo das
   * equipes as pendências decididas depois que ele foi carregado (REVIEW T065, A-2)
   */
  reviewedCount: number;
  // Métodos
  /**
   * Dias e resumo em paralelo (network-first); `memberId` → histórico de outro membro;
   * `filter` → só os dias com pendência ou com marcação manual (o resumo é sempre do período).
   */
  load: (range: DateRangeQuery, memberId?: number | null, filter?: PunchDayFilter) => Promise<void>;
  /** Recarrega o último período pedido */
  reload: () => Promise<void>;
  /** Marcação manual (inclusão ou correção) — sempre pendente; recarrega o período */
  createManual: (data: ManualPunchInput) => Promise<PunchInfo>;
  /** Cancela um pedido manual pendente do próprio usuário; recarrega o período */
  cancel: (punchId: number) => Promise<void>;
  /**
   * Aprova ou rejeita uma marcação de outro membro, com atualização otimista (reverte em erro;
   * 409 recarrega o período). Depois de decidir, recarrega o dia e o resumo (lição N-02).
   */
  review: (decision: HistoryReviewDecision, punchId: number, note?: string | null) => Promise<PunchInfo>;
  /** Detalhe da marcação com o histórico de status */
  getPunch: (punchId: number) => Promise<PunchInfo>;
  /**
   * Justifica um dia (feature 012): `memberId` nulo → o próprio usuário (`POST justifications/me`,
   * nasce `pending`, ou `approved` se for o dono); senão o responsável registra para o membro
   * (`approved`). Não recarrega: a tela recarrega o período ao fechar o modal (inclusive no 409).
   */
  justify: (memberId: number | null, data: DayJustificationInput) => Promise<DayJustification>;
  /** Cancela o próprio pedido `pending` ou remove (responsável) uma justificativa; recarrega o período */
  removeJustification: (justificationId: number) => Promise<DayJustification>;
  clearError: () => void;
}

interface LastRequest {
  range: DateRangeQuery;
  memberId: number | null;
  filter: PunchDayFilter;
}

const HistoryContext = createContext<HistoryContextType | undefined>(undefined);

/** Troca uma marcação (e, se pedido, a original que ela corrige) em todos os dias. */
const replacePunch = (
  days: DayRecord[],
  punchId: number,
  update: (punch: PunchInfo) => PunchInfo,
  originalStatus?: PunchStatus,
): DayRecord[] =>
  days.map((day) => {
    const target = day.punches.find((punch) => punch.punchId === punchId);
    if (!target) return day;
    return {
      ...day,
      punches: day.punches.map((punch) => {
        if (punch.punchId === punchId) return update(punch);
        if (originalStatus && target.replacesPunchId === punch.punchId) return { ...punch, status: originalStatus };
        return punch;
      }),
    };
  });

/** Histórico por dia, resumo de horas e marcação manual (US5, FR-015–FR-017). */
export const HistoryProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany, me } = useCompany();
  const companyId = activeCompany?.companyId ?? null;
  const [days, setDays] = useState<DayRecord[]>([]);
  const [summary, setSummary] = useState<HoursSummary | null>(null);
  const [memberId, setMemberId] = useState<number | null>(null);
  const [filter, setFilter] = useState<PunchDayFilter>("all");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [stale, setStale] = useState(false);
  const [fetchedAt, setFetchedAt] = useState<string | null>(null);
  const [reviewing, setReviewing] = useState<number[]>([]);
  const [reviewedCount, setReviewedCount] = useState(0);
  const [trackedCompany, setTrackedCompany] = useState<number | null>(companyId);
  const requestId = useRef(0);
  const lastRequest = useRef<LastRequest | null>(null);
  const daysRef = useRef(days);
  daysRef.current = days;
  /** Análises em andamento (síncrono, para a recarga do dia não atropelar outra análise) */
  const reviewingRef = useRef<Set<number>>(new Set());
  /** Última recarga pedida por dia (respostas antigas são descartadas) */
  const dayRefreshTickets = useRef<Map<string, number>>(new Map());

  // Troca de empresa: nada da anterior aparece na nova
  if (trackedCompany !== companyId) {
    setTrackedCompany(companyId);
    setDays([]);
    setSummary(null);
    setMemberId(null);
    setFilter("all");
    setError(null);
    setStale(false);
    setFetchedAt(null);
    setReviewing([]);
    setReviewedCount(0);
  }

  const handleError = useCallback((err: unknown): never => {
    setError(toErrorMessage(err));
    throw err;
  }, []);

  const load = useCallback(
    async (range: DateRangeQuery, target: number | null = null, dayFilter: PunchDayFilter = "all"): Promise<void> => {
      if (companyId === null) return;
      const ticket = ++requestId.current;
      const previous = lastRequest.current;
      lastRequest.current = { range, memberId: target, filter: dayFilter };
      // Outro membro ou outro filtro: não mostra os dias anteriores enquanto carrega
      if (previous && (previous.memberId !== target || previous.filter !== dayFilter)) {
        setDays([]);
        if (previous.memberId !== target) setSummary(null);
      }
      setMemberId(target);
      setFilter(dayFilter);
      try {
        setLoading(true);
        setError(null);
        const [dayResult, summaryResult] = await Promise.all([
          target === null
            ? punchService.getMyDays(companyId, range, dayFilter)
            : punchService.getMemberDays(companyId, target, range, dayFilter),
          target === null
            ? summaryService.getMine(companyId, range)
            : summaryService.getMember(companyId, target, range),
        ]);
        if (ticket !== requestId.current) return;
        setDays(dayResult.data);
        setSummary(summaryResult.data);
        setStale(dayResult.stale || summaryResult.stale);
        setFetchedAt(dayResult.stale ? dayResult.fetchedAt : summaryResult.fetchedAt);
      } catch (err) {
        if (ticket === requestId.current) setError(toErrorMessage(err));
      } finally {
        if (ticket === requestId.current) setLoading(false);
      }
    },
    [companyId],
  );

  const reload = useCallback(async (): Promise<void> => {
    const last = lastRequest.current;
    if (last) await load(last.range, last.memberId, last.filter);
  }, [load]);

  const createManual = useCallback(
    async (data: ManualPunchInput): Promise<PunchInfo> => {
      try {
        if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
        setError(null);
        const created = await punchService.createManual(companyId, data);
        void reload();
        return created;
      } catch (err) {
        return handleError(err);
      }
    },
    [companyId, reload, handleError],
  );

  const cancel = useCallback(
    async (punchId: number): Promise<void> => {
      try {
        if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
        setError(null);
        await punchService.cancel(companyId, punchId);
        // Reflete na hora (o servidor confirma na recarga)
        setDays((previous) =>
          previous.map((day) => ({
            ...day,
            punches: day.punches.map((punch): PunchInfo =>
              punch.punchId === punchId ? { ...punch, status: "cancelled" } : punch,
            ),
          })),
        );
        void reload();
      } catch (err) {
        handleError(err);
      }
    },
    [companyId, reload, handleError],
  );

  const justify = useCallback(
    async (target: number | null, data: DayJustificationInput): Promise<DayJustification> => {
      if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
      // Erro fica no modal (Notice); não vai para o `error` da lista
      const justificationService = await loadJustificationService();
      return target === null
        ? justificationService.createForSelf(companyId, data)
        : justificationService.createForMember(companyId, target, data);
    },
    [companyId],
  );

  const removeJustification = useCallback(
    async (justificationId: number): Promise<DayJustification> => {
      if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
      try {
        const justificationService = await loadJustificationService();
        return await justificationService.remove(companyId, justificationId);
      } finally {
        // Sucesso ou 409 ("já mudou"): a lista volta a refletir o servidor
        void reload();
      }
    },
    [companyId, reload],
  );

  /**
   * N-02: decidir uma marcação muda os períodos calculados pelo servidor para as OUTRAS marcações
   * do dia e os totais do período. Recarrega só o dia (filtro `all`, para o dia continuar na lista
   * mesmo sem pendências) e o resumo; falha na recarga mantém a linha devolvida pela análise.
   */
  const refreshDay = useCallback(
    async (date: string): Promise<void> => {
      const last = lastRequest.current;
      if (companyId === null || !last || last.memberId === null) return;
      const target = last.memberId;
      const ticket = (dayRefreshTickets.current.get(date) ?? 0) + 1;
      dayRefreshTickets.current.set(date, ticket);
      try {
        const [dayResult, summaryResult] = await Promise.all([
          punchService.getMemberDays(companyId, target, { start: date, end: date }),
          summaryService.getMember(companyId, target, last.range),
        ]);
        if (lastRequest.current?.memberId !== target) return;
        if (!summaryResult.stale) setSummary(summaryResult.data);
        if (dayResult.stale || dayRefreshTickets.current.get(date) !== ticket) return;
        const record = dayResult.data.find((item) => item.date === date);
        if (!record) return;
        // Outra análise deste dia ainda em andamento: ela mesma recarrega o dia ao terminar
        const current = daysRef.current.find((day) => day.date === date);
        if (current?.punches.some((punch) => reviewingRef.current.has(punch.punchId))) return;
        setDays((previous) => previous.map((day) => (day.date === date ? record : day)));
      } catch {
        // Sem conexão ou erro: mantém a linha atualizada pela resposta da análise
      }
    },
    [companyId],
  );

  const review = useCallback(
    async (decision: HistoryReviewDecision, punchId: number, note?: string | null): Promise<PunchInfo> => {
      if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
      const snapshot = daysRef.current;
      const date = snapshot.find((day) => day.punches.some((punch) => punch.punchId === punchId))?.date ?? null;
      const nextStatus: PunchStatus = decision === "approve" ? "approved" : "rejected";
      const trimmedNote = note?.trim() ? note.trim() : null;
      reviewingRef.current.add(punchId);
      setError(null);
      setReviewing((previous) => [...previous, punchId]);
      // Otimista: a linha muda na hora (aprovar uma correção substitui a original)
      setDays((previous) =>
        replacePunch(
          previous,
          punchId,
          (punch) => ({
            ...punch,
            status: nextStatus,
            countsAsWorked: decision === "approve",
            review: { by: me?.name ?? "", at: new Date().toISOString(), note: trimmedNote },
          }),
          decision === "approve" ? "superseded" : undefined,
        ),
      );
      try {
        const body = { note: trimmedNote };
        const result =
          decision === "approve"
            ? await approvalService.approve(companyId, punchId, body)
            : await approvalService.reject(companyId, punchId, body);
        setDays((previous) =>
          replacePunch(previous, punchId, () => result, result.status === "approved" ? "superseded" : undefined),
        );
        reviewingRef.current.delete(punchId);
        setReviewedCount((count) => count + 1);
        if (date) void refreshDay(date);
        return result;
      } catch (err) {
        // Reverte e, se outra pessoa já analisou, traz a situação atual
        setDays(snapshot);
        if (isApiError(err) && err.status === ALREADY_REVIEWED_STATUS) void reload();
        return handleError(err);
      } finally {
        reviewingRef.current.delete(punchId);
        setReviewing((previous) => previous.filter((id) => id !== punchId));
      }
    },
    [companyId, me, refreshDay, reload, handleError],
  );

  const getPunch = useCallback(
    async (punchId: number): Promise<PunchInfo> => {
      if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
      return punchService.getPunch(companyId, punchId);
    },
    [companyId],
  );

  const clearError = useCallback(() => setError(null), []);

  const value = useMemo<HistoryContextType>(
    () => ({
      days,
      summary,
      memberId,
      filter,
      loading,
      error,
      stale,
      fetchedAt,
      reviewing,
      reviewedCount,
      load,
      reload,
      createManual,
      cancel,
      review,
      getPunch,
      justify,
      removeJustification,
      clearError,
    }),
    [
      days,
      summary,
      memberId,
      filter,
      loading,
      error,
      stale,
      fetchedAt,
      reviewing,
      reviewedCount,
      load,
      reload,
      createManual,
      cancel,
      review,
      getPunch,
      justify,
      removeJustification,
      clearError,
    ],
  );

  return <HistoryContext.Provider value={value}>{children}</HistoryContext.Provider>;
};

export default HistoryContext;
