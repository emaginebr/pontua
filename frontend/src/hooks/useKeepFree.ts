import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { clearPlanIntent } from "../utils/planIntent";

/**
 * "Seguir no Grátis" do `ChosenPlanCard` (feature 006, components.md §16.2/§16.3): remove a
 * intenção, anuncia pelo `status` sempre montado na página e leva o foco ao `h1` da tela (nunca
 * fica no `body`). `onKept` roda depois de limpar (ex.: tirar `?plano&periodo` da URL).
 */
export const useKeepFree = (onKept?: () => void): { announcement: string; keepFree: () => void } => {
  const { t } = useTranslation();
  const [announcement, setAnnouncement] = useState("");
  const keepFree = useCallback(() => {
    clearPlanIntent();
    onKept?.();
    // Chave registrada pelo chunk do cartão, já carregado quando o botão existe
    setAnnouncement(t("auth:chosenPlan.keptFree"));
    requestAnimationFrame(() =>
      (document.querySelector<HTMLElement>("#conteudo h1") ?? document.querySelector<HTMLElement>("h1"))?.focus(),
    );
  }, [t, onKept]);
  return { announcement, keepFree };
};

export default useKeepFree;
