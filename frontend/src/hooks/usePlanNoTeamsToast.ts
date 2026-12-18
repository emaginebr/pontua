import { createElement, useCallback } from "react";
import { useTranslation } from "react-i18next";
import { UpgradeLink } from "../components/UpgradeLink";
import { useFooterToast } from "./useFooterToast";
import type { CloseFooterToast } from "./useFooterToast";

/** Id fixo do toast: voltar à aba atualiza o mesmo toast em vez de duplicar (§13.3.1). */
export const PLAN_NO_TEAMS_TOAST_ID = "plan-no-teams";

/** Toast com conteúdo empilhado (texto + botão embaixo) — a coluna de texto ocupa o espaço todo. */
const STACKED_TOAST_CLASS = "pt-toast-stacked";

/** Marca de "já fechado nesta sessão" por empresa (sessionStorage). */
export const planNoTeamsHintKey = (companyId: number): string => `pontua:hint:planNoTeams:${companyId}`;

/**
 * Aviso "Seu plano não permite criar equipes" como toast no rodapé (components.md §13.3.1), sobre
 * `useFooterToast`: `info`, com o botão "Fazer upgrade" (`UpgradeLink` `button`, um `<a>`) abaixo
 * do texto. Tocar "Fazer upgrade" conta como fechar (grava
 * `sessionStorage["pontua:hint:planNoTeams:<companyId>"]`).
 *
 * - `show`: condições de exibição decididas pela tela (responsável, plano sem equipes, visão
 *   "Todos os colaboradores", carregado, sem aviso de migração).
 */
export const usePlanNoTeamsToast = (show: boolean, companyId: number | null): boolean => {
  const { t } = useTranslation();
  const text = t("plano:limit.noTeamsToast");
  // Botão "Fazer upgrade" ABAIXO do texto (não no slot `action`, que fica em linha e espreme o
  // texto): título e descrição usam a largura toda; botão de largura total no celular
  const description = useCallback(
    (close: CloseFooterToast) =>
      createElement(
        "span",
        { className: "flex flex-col gap-2.5" },
        createElement("span", null, text),
        createElement(UpgradeLink, { canManage: true, variant: "button", onClick: close }),
      ),
    [text],
  );
  return useFooterToast({
    id: PLAN_NO_TEAMS_TOAST_ID,
    show,
    hintKey: companyId === null ? null : planNoTeamsHintKey(companyId),
    title: t("plano:limit.noTeamsTitle"),
    description,
    variant: "info",
    className: STACKED_TOAST_CLASS,
  });
};

export default usePlanNoTeamsToast;
