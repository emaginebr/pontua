import { useCallback, useState } from "react";
import { toErrorMessage } from "../Services/apiClient";
import type { SavedCardInfo } from "../types/payment";
import { useBilling } from "./useBilling";
import { usePlan } from "./usePlan";

export interface UseSavedCardResult {
  /** Bandeira, final e data do cartão salvo (`PlanOverview.savedCard`); nulo sem cartão */
  savedCard: SavedCardInfo | null;
  /** O ambiente permite salvar cartão (`payments.savedCardEnabled`) */
  enabled: boolean;
  removing: boolean;
  /** Erro da última remoção (mensagem da API) */
  error: string | null;
  /** Remove o cartão salvo e recarrega o plano; devolve a mensagem da API ou `null` se falhou */
  remove: () => Promise<string | null>;
  /** Recarrega o plano (ex.: depois de `saved_card_unavailable`) */
  reload: () => Promise<void>;
  clearError: () => void;
}

/**
 * Cartão salvo da empresa (feature 008, US6). **Só bandeira, final e data** — vêm do
 * `PlanOverview` do `PlanContext`; o token e o número nunca chegam ao app e nada de cartão vai para
 * Context, storage ou URL. A remoção usa o `BillingContext` (`DELETE saved-card`).
 */
export const useSavedCard = (): UseSavedCardResult => {
  const { overview, loadOverview } = usePlan();
  const { removeSavedCard } = useBilling();
  const [removing, setRemoving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const remove = useCallback(async (): Promise<string | null> => {
    setRemoving(true);
    setError(null);
    try {
      const message = await removeSavedCard();
      await loadOverview();
      return message;
    } catch (err) {
      setError(toErrorMessage(err));
      return null;
    } finally {
      setRemoving(false);
    }
  }, [removeSavedCard, loadOverview]);

  const clearError = useCallback(() => setError(null), []);

  return {
    savedCard: overview?.savedCard ?? null,
    enabled: overview?.payments.savedCardEnabled ?? false,
    removing,
    error,
    remove,
    reload: loadOverview,
    clearError,
  };
};

export default useSavedCard;
