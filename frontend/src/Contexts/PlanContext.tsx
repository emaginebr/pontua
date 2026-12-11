import { createContext, useCallback, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import i18n from "../i18n";
import { useCompany } from "../hooks/useCompany";
import { isApiError, toErrorMessage } from "../Services/apiClient";
import { planService } from "../Services/planService";
import type {
  BillingPeriod,
  PaymentMethodInsertInfo,
  PlanChangeInfo,
  PlanChangeInsertInfo,
  PlanChangeResult,
  PlanCode,
  PlanOverview,
  PlanPreviewInfo,
} from "../types/plan";

export interface PlanContextType {
  // Estado
  /** Catálogo, assinatura e uso da empresa ativa (nulo até a primeira carga) */
  overview: PlanOverview | null;
  loading: boolean;
  /** Erro da carga do `overview` */
  error: string | null;
  /** A última falha da carga foi por falta de conexão */
  offline: boolean;
  /** Histórico de trocas (só o responsável; nulo até abrir a seção) */
  history: PlanChangeInfo[] | null;
  historyLoading: boolean;
  historyError: string | null;
  // Métodos
  loadOverview: () => Promise<void>;
  /** Troca o plano; depois recarrega a empresa ativa (`company.plan`). Erros são relançados */
  change: (data: PlanChangeInsertInfo) => Promise<PlanChangeResult>;
  /** Cancela a troca agendada; depois recarrega o `overview` e a empresa ativa */
  cancelScheduled: () => Promise<void>;
  /**
   * Depois de um pagamento confirmado ou de uma cobrança cancelada (005): recarrega o `overview`
   * e a empresa ativa (limites novos valem na hora)
   */
  refreshAfterPayment: () => Promise<void>;
  /** Troca o meio das renovações (005); depois recarrega o `overview`. Erros são relançados */
  changePaymentMethod: (data: PaymentMethodInsertInfo) => Promise<void>;
  /**
   * Cotação da troca (008, `GET plan/preview`; só o responsável): preço cheio, crédito
   * proporcional, total agora e próxima cobrança. Não fica no estado (cada passo de resumo busca a
   * sua). Erros são relançados
   */
  getPreview: (plan: PlanCode, billingPeriod: BillingPeriod) => Promise<PlanPreviewInfo>;
  loadHistory: () => Promise<void>;
  clearError: () => void;
}

const PlanContext = createContext<PlanContextType | undefined>(undefined);

/** Plano de assinatura da empresa ativa (feature 004, skill `react-architecture`). */
export const PlanProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany, reloadActiveCompany } = useCompany();
  const companyId = activeCompany?.companyId ?? null;
  const [overview, setOverview] = useState<PlanOverview | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [offline, setOffline] = useState(false);
  const [history, setHistory] = useState<PlanChangeInfo[] | null>(null);
  const [historyLoading, setHistoryLoading] = useState(false);
  const [historyError, setHistoryError] = useState<string | null>(null);
  const [trackedCompany, setTrackedCompany] = useState<number | null>(companyId);
  const requestId = useRef(0);
  const historyRequestId = useRef(0);

  // Troca de empresa: o plano anterior não vale mais
  if (trackedCompany !== companyId) {
    setTrackedCompany(companyId);
    setOverview(null);
    setError(null);
    setOffline(false);
    setHistory(null);
    setHistoryError(null);
  }

  const handleError = useCallback((err: unknown): never => {
    setError(toErrorMessage(err));
    throw err;
  }, []);

  const requireCompany = useCallback((): number => {
    if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
    return companyId;
  }, [companyId]);

  const loadOverview = useCallback(async (): Promise<void> => {
    if (companyId === null) return;
    const ticket = ++requestId.current;
    try {
      setLoading(true);
      setError(null);
      setOffline(false);
      const data = await planService.getOverview(companyId);
      if (ticket !== requestId.current) return;
      setOverview(data);
    } catch (err) {
      if (ticket !== requestId.current) return;
      setError(toErrorMessage(err));
      setOffline(isApiError(err) && err.offline);
    } finally {
      if (ticket === requestId.current) setLoading(false);
    }
  }, [companyId]);

  const loadHistory = useCallback(async (): Promise<void> => {
    if (companyId === null) return;
    const ticket = ++historyRequestId.current;
    try {
      setHistoryLoading(true);
      setHistoryError(null);
      const data = await planService.getHistory(companyId);
      if (ticket === historyRequestId.current) setHistory(data);
    } catch (err) {
      if (ticket === historyRequestId.current) setHistoryError(toErrorMessage(err));
    } finally {
      if (ticket === historyRequestId.current) setHistoryLoading(false);
    }
  }, [companyId]);

  /** Depois de qualquer troca: histórico desatualizado e `company.plan` recarregado. */
  const afterChange = useCallback(async (): Promise<void> => {
    setHistory(null);
    await reloadActiveCompany();
  }, [reloadActiveCompany]);

  const change = useCallback(
    async (data: PlanChangeInsertInfo): Promise<PlanChangeResult> => {
      try {
        const id = requireCompany();
        setError(null);
        const result = await planService.change(id, data);
        // Invalida cargas em andamento do overview anterior
        requestId.current += 1;
        setOverview(result.overview);
        setLoading(false);
        await afterChange();
        return result;
      } catch (err) {
        // Pagamento recusado também grava histórico
        setHistory(null);
        return handleError(err);
      }
    },
    [requireCompany, afterChange, handleError],
  );

  const cancelScheduled = useCallback(async (): Promise<void> => {
    try {
      const id = requireCompany();
      setError(null);
      await planService.cancelScheduled(id);
      await Promise.all([loadOverview(), afterChange()]);
    } catch (err) {
      handleError(err);
    }
  }, [requireCompany, loadOverview, afterChange, handleError]);

  const refreshAfterPayment = useCallback(async (): Promise<void> => {
    await Promise.all([loadOverview(), afterChange()]);
  }, [loadOverview, afterChange]);

  const changePaymentMethod = useCallback(
    async (data: PaymentMethodInsertInfo): Promise<void> => {
      const id = requireCompany();
      await planService.changePaymentMethod(id, data);
      await loadOverview();
    },
    [requireCompany, loadOverview],
  );

  const getPreview = useCallback(
    async (plan: PlanCode, billingPeriod: BillingPeriod): Promise<PlanPreviewInfo> =>
      planService.preview(requireCompany(), plan, billingPeriod),
    [requireCompany],
  );

  const clearError = useCallback(() => setError(null), []);

  const value = useMemo<PlanContextType>(
    () => ({
      getPreview,
      overview,
      loading,
      error,
      offline,
      history,
      historyLoading,
      historyError,
      loadOverview,
      change,
      cancelScheduled,
      refreshAfterPayment,
      changePaymentMethod,
      loadHistory,
      clearError,
    }),
    [
      getPreview,
      overview,
      loading,
      error,
      offline,
      history,
      historyLoading,
      historyError,
      loadOverview,
      change,
      cancelScheduled,
      refreshAfterPayment,
      changePaymentMethod,
      loadHistory,
      clearError,
    ],
  );

  return <PlanContext.Provider value={value}>{children}</PlanContext.Provider>;
};

export default PlanContext;
