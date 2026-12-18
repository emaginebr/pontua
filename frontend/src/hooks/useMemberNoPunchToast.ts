import { createElement } from "react";
import { useTranslation } from "react-i18next";
import { TimerOff } from "lucide-react";
import type { MemberInfo } from "../types/member";
import { formatYmdNumeric } from "../utils/dateTime";
import { useFooterToast } from "./useFooterToast";

/** Id fixo: só há uma tela de colaborador por vez (§13.3.2). */
export const MEMBER_NO_PUNCH_TOAST_ID = "member-no-punch";

/** Tom exempt (faixa e ícone em `--pt-exempt`, index.css). */
const EXEMPT_TOAST_CLASS = "pt-toast-exempt";

/** Marca de "já fechado nesta sessão" por empresa, colaborador e data da mudança. */
export const memberNoPunchHintKey = (companyId: number, memberId: number, since: string | null): string =>
  `pontua:hint:memberNoPunch:${companyId}:${memberId}:${since ?? "none"}`;

const ICON = createElement(TimerOff, { className: "size-5", "aria-hidden": true });

/**
 * Aviso "<nome> não registra ponto (desde <data>)" como toast no rodapé, na tela de pontos do
 * colaborador (components.md §13.3.2), sobre `useFooterToast`: toast padrão em tom exempt, ícone
 * `TimerOff`, sem ação. Trocar de colaborador ou de data muda a chave: dispensa e reemite.
 *
 * - `member`: colaborador carregado (`null` enquanto carrega).
 * - `since`: data desde a qual não registra ponto (`null` = sem data conhecida).
 * - `show`: `!recordsToday` — some se o colaborador voltar a registrar ponto.
 */
export const useMemberNoPunchToast = (
  member: MemberInfo | null,
  since: string | null,
  companyId: number | null,
  show: boolean,
): boolean => {
  const { t } = useTranslation();
  const name = member ? (member.name.split(" ")[0] ?? member.name) : "";
  const position = member?.position?.name ?? t("equipes:picker.noPosition");
  return useFooterToast({
    id: MEMBER_NO_PUNCH_TOAST_ID,
    show: show && member !== null,
    hintKey: member === null || companyId === null ? null : memberNoPunchHintKey(companyId, member.memberId, since),
    title: since
      ? t("equipes:collaborator.noPunchToast.titleSince", { name, date: formatYmdNumeric(since) })
      : t("equipes:collaborator.noPunchToast.title", { name }),
    description: t("equipes:collaborator.noPunchToast.description", { position }),
    icon: ICON,
    className: EXEMPT_TOAST_CLASS,
  });
};

export default useMemberNoPunchToast;
