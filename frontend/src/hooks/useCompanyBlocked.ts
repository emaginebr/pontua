import { useCallback, useState } from "react";
import { useCompany } from "./useCompany";
import { isCompanyBlockedError } from "../Services/apiClient";
import { isCompanyBlocked } from "../utils/plan";

export interface CompanyBlockedState {
  /** Empresa ativa bloqueada por falta de pagamento (também com o cache, sem conexão) */
  blocked: boolean;
  /** Mensagem do último `422 company_blocked` (corrida: o bloqueio chegou depois da tela) */
  blockedError: string | null;
  /**
   * Trata o erro se for `company_blocked`: guarda a mensagem para o aviso em linha e recarrega a
   * empresa (as ações passam a aparecer bloqueadas). Devolve `true` quando tratou
   */
  handleBlockedError: (err: unknown) => boolean;
}

/** Bloqueio por falta de pagamento nas telas de ação (feature 005, components.md §15.9). */
export const useCompanyBlocked = (): CompanyBlockedState => {
  const { activeCompany, reloadActiveCompany } = useCompany();
  const [blockedError, setBlockedError] = useState<string | null>(null);

  const handleBlockedError = useCallback(
    (err: unknown): boolean => {
      if (!isCompanyBlockedError(err)) return false;
      setBlockedError(err.mensagem);
      void reloadActiveCompany();
      return true;
    },
    [reloadActiveCompany],
  );

  return { blocked: isCompanyBlocked(activeCompany), blockedError, handleBlockedError };
};

export default useCompanyBlocked;
