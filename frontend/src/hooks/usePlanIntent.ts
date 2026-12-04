import { useEffect, useState } from "react";
import { PLAN_INTENT_EVENT, PLAN_INTENT_STORAGE_KEY, readPlanIntent } from "../utils/planIntent";
import type { PlanIntent } from "../utils/planIntent";

/**
 * Intenção de compra atual (feature 006, R-02), reativa: atualiza ao gravar nesta aba (evento
 * local `pontua:planIntent`) e em outras abas (evento `storage`). Inválida ou expirada = `null`.
 */
export const usePlanIntent = (): PlanIntent | null => {
  const [intent, setIntent] = useState<PlanIntent | null>(() => readPlanIntent());

  useEffect(() => {
    const refresh = () => setIntent(readPlanIntent());
    const onStorage = (event: StorageEvent) => {
      if (event.key === null || event.key === PLAN_INTENT_STORAGE_KEY) refresh();
    };
    // Pode ter mudado entre o primeiro render e a inscrição
    refresh();
    window.addEventListener(PLAN_INTENT_EVENT, refresh);
    window.addEventListener("storage", onStorage);
    return () => {
      window.removeEventListener(PLAN_INTENT_EVENT, refresh);
      window.removeEventListener("storage", onStorage);
    };
  }, []);

  return intent;
};

export default usePlanIntent;
