import { createContext, useCallback, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import i18n from "../i18n";
import { useCompany } from "../hooks/useCompany";
import { toErrorMessage } from "../Services/apiClient";
import { billingService } from "../Services/billingService";
import { paymentService } from "../Services/paymentService";
import type { BillingProfileInfo, BillingProfileInsertInfo } from "../types/billing";
import type { PaymentCheckoutResult, PaymentDetailInfo, PaymentInfo, PaymentInsertInfo } from "../types/payment";

export interface BillingContextType {
  // Estado
  /** Dados de cobrança da empresa ativa (`null` = sem perfil ou ainda não carregado) */
  profile: BillingProfileInfo | null;
  /** A carga do perfil terminou (distingue "sem perfil" de "não carregado") */
  profileLoaded: boolean;
  loading: boolean;
  /** Erro da carga do perfil */
  error: string | null;
  /** Lista de cobranças (só o responsável; nula até a seção "Cobranças" abrir) */
  payments: PaymentInfo[] | null;
  paymentsLoading: boolean;
  paymentsError: string | null;
  // Métodos
  /** Carrega a lista de cobranças (`GET payments`, máx. 50, mais recentes primeiro) */
  loadPayments: () => Promise<void>;
  /** Carrega o perfil (só o responsável; não é chamado sozinho — nada de pagamento carrega sem a tela pedir) */
  loadProfile: () => Promise<void>;
  /** Cria/atualiza o perfil e guarda o resultado. Erros (400 por campo, 503) são relançados */
  saveProfile: (data: BillingProfileInsertInfo) => Promise<BillingProfileInfo>;
  /** Cobrança com instruções (consulta da espera do pagamento). Erros são relançados */
  getPayment: (paymentId: number) => Promise<PaymentDetailInfo>;
  /** Cancela a tentativa de troca pendente. Erros são relançados */
  cancelPayment: (paymentId: number) => Promise<void>;
  /**
   * Paga uma renovação em aberto (`POST payments/{id}/pay`). O bloco de pagamento vai direto no
   * corpo da requisição e não é guardado. Erros são relançados
   */
  payPayment: (paymentId: number, payment: PaymentInsertInfo) => Promise<PaymentCheckoutResult>;
  /** PDF do boleto baixado com o token. Erros são relançados */
  downloadBoleto: (paymentId: number) => Promise<Blob>;
  /**
   * Remove o cartão salvo (`DELETE saved-card`; permitido no bloqueio) e devolve a mensagem da API
   * ("Cartão removido."). Erros são relançados. O cartão salvo em si (bandeira, final, data) vem do
   * `PlanOverview` — use `useSavedCard`
   */
  removeSavedCard: () => Promise<string>;
  clearError: () => void;
}

const BillingContext = createContext<BillingContextType | undefined>(undefined);

/**
 * Dados de cobrança e cobranças da empresa ativa (feature 005, skill `react-architecture`). Nada
 * é carregado ao montar e nada vai para o cache offline (contracts/ui-routes.md › Nada de
 * pagamento em cache offline).
 */
export const BillingProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany } = useCompany();
  const companyId = activeCompany?.companyId ?? null;
  const [profile, setProfile] = useState<BillingProfileInfo | null>(null);
  const [profileLoaded, setProfileLoaded] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [payments, setPayments] = useState<PaymentInfo[] | null>(null);
  const [paymentsLoading, setPaymentsLoading] = useState(false);
  const [paymentsError, setPaymentsError] = useState<string | null>(null);
  const [trackedCompany, setTrackedCompany] = useState<number | null>(companyId);
  const requestId = useRef(0);
  const paymentsRequestId = useRef(0);

  // Troca de empresa: os dados de cobrança anteriores não valem mais
  if (trackedCompany !== companyId) {
    setTrackedCompany(companyId);
    setProfile(null);
    setProfileLoaded(false);
    setError(null);
    setPayments(null);
    setPaymentsError(null);
  }

  const requireCompany = useCallback((): number => {
    if (companyId === null) throw new Error(i18n.t("erros:semEmpresa"));
    return companyId;
  }, [companyId]);

  const loadProfile = useCallback(async (): Promise<void> => {
    if (companyId === null) return;
    const ticket = ++requestId.current;
    try {
      setLoading(true);
      setError(null);
      const data = await billingService.getProfile(companyId);
      if (ticket !== requestId.current) return;
      setProfile(data);
      setProfileLoaded(true);
    } catch (err) {
      if (ticket === requestId.current) setError(toErrorMessage(err));
    } finally {
      if (ticket === requestId.current) setLoading(false);
    }
  }, [companyId]);

  const loadPayments = useCallback(async (): Promise<void> => {
    if (companyId === null) return;
    const ticket = ++paymentsRequestId.current;
    try {
      setPaymentsLoading(true);
      setPaymentsError(null);
      const data = await paymentService.list(companyId);
      if (ticket === paymentsRequestId.current) setPayments(data);
    } catch (err) {
      if (ticket === paymentsRequestId.current) setPaymentsError(toErrorMessage(err));
    } finally {
      if (ticket === paymentsRequestId.current) setPaymentsLoading(false);
    }
  }, [companyId]);

  const saveProfile = useCallback(
    async (data: BillingProfileInsertInfo): Promise<BillingProfileInfo> => {
      const id = requireCompany();
      const saved = await billingService.saveProfile(id, data);
      // Invalida cargas em andamento do perfil anterior
      requestId.current += 1;
      setProfile(saved);
      setProfileLoaded(true);
      setLoading(false);
      setError(null);
      return saved;
    },
    [requireCompany],
  );

  const getPayment = useCallback(
    async (paymentId: number): Promise<PaymentDetailInfo> => paymentService.get(requireCompany(), paymentId),
    [requireCompany],
  );

  const cancelPayment = useCallback(
    async (paymentId: number): Promise<void> => {
      await paymentService.cancel(requireCompany(), paymentId);
      // A lista (se aberta) fica desatualizada: recarrega ao abrir de novo
      setPayments(null);
    },
    [requireCompany],
  );

  const payPayment = useCallback(
    async (paymentId: number, payment: PaymentInsertInfo): Promise<PaymentCheckoutResult> => {
      const id = requireCompany();
      try {
        return await paymentService.pay(id, paymentId, payment);
      } finally {
        // A situação da cobrança mudou (paga, em análise ou recusada): a lista recarrega ao abrir
        setPayments(null);
      }
    },
    [requireCompany],
  );

  const downloadBoleto = useCallback(
    async (paymentId: number): Promise<Blob> => paymentService.downloadBoleto(requireCompany(), paymentId),
    [requireCompany],
  );

  const removeSavedCard = useCallback(async (): Promise<string> => {
    const result = await billingService.deleteSavedCard(requireCompany());
    return result?.mensagem ?? i18n.t("pagamento:savedCard.removed");
  }, [requireCompany]);

  const clearError = useCallback(() => setError(null), []);

  const value = useMemo<BillingContextType>(
    () => ({
      removeSavedCard,
      profile,
      profileLoaded,
      loading,
      error,
      payments,
      paymentsLoading,
      paymentsError,
      loadPayments,
      loadProfile,
      saveProfile,
      getPayment,
      cancelPayment,
      payPayment,
      downloadBoleto,
      clearError,
    }),
    [
      removeSavedCard,
      payPayment,
      downloadBoleto,
      profile,
      profileLoaded,
      loading,
      error,
      payments,
      paymentsLoading,
      paymentsError,
      loadPayments,
      loadProfile,
      saveProfile,
      getPayment,
      cancelPayment,
      clearError,
    ],
  );

  return <BillingContext.Provider value={value}>{children}</BillingContext.Provider>;
};

export default BillingContext;
