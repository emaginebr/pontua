import { useEffect } from "react";
import { useAuth } from "../../hooks/useAuth";
import { useCompany } from "../../hooks/useCompany";
import type { CompanyInfo } from "../../types/company";
import type { BillingPeriod, PlanCode } from "../../types/plan";

/** Situação do pagamento levada ao passo 6 (components.md §17.7). */
export type SignupPaymentState = "free" | "confirmed" | "waiting" | "deferred";

/** `location.state` do passo 6. */
export interface DoneStepState {
  payment: SignupPaymentState;
  plan?: PlanCode;
  period?: BillingPeriod | null;
  /** Cobrança gerada no cartão (aguardando: linha `cadastro.done.cardPendingHint`, §18.4) */
  card?: boolean;
}

export interface SignupCompany {
  /** Empresa criada no passo 3 (a ativa) */
  company: CompanyInfo | null;
  /** Primeira carga das empresas em andamento */
  loading: boolean;
  /** Falha da carga, sem empresa */
  error: string | null;
  retry: () => void;
}

/**
 * Passos 4–6: a empresa do assistente. Garante que a empresa ativa é a criada no passo 3
 * (`onboarding.companyId`) e expõe carga/erro da primeira leitura.
 */
export const useSignupCompany = (): SignupCompany => {
  const { user } = useAuth();
  const { activeCompany, initialized, loading, error, refresh, selectCompany } = useCompany();
  const targetId = user?.onboarding.companyId ?? null;
  const activeId = activeCompany?.companyId ?? null;

  useEffect(() => {
    if (!initialized || loading || targetId === null || activeId === null || activeId === targetId) return;
    void selectCompany(targetId).catch(() => undefined);
  }, [initialized, loading, targetId, activeId, selectCompany]);

  return {
    company: activeCompany,
    loading: !initialized || (activeCompany === null && loading),
    error: activeCompany === null && initialized && !loading ? (error ?? "") : null,
    retry: () => void refresh(),
  };
};
