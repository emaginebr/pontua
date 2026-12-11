import { useCallback } from "react";
import { useTranslation } from "react-i18next";
import type { InvitationInfo } from "../types/invitation";
import { notifyError, notifySuccess } from "../utils/notify";
import { canShare, copyText, shareLink } from "../utils/share";
import { useCompany } from "./useCompany";

export interface InviteSharing {
  /** Menu nativo (ou cópia, sem suporte); avisa por toast quando copiou ou falhou */
  share: (invitation: InvitationInfo) => Promise<void>;
  /** Copia o link; devolve `true` quando copiou */
  copy: (invitation: InvitationInfo) => Promise<boolean>;
  /** O aparelho oferece o menu nativo de compartilhar */
  shareSupported: boolean;
}

/** Compartilhar e copiar links de convite (usado em `/company/invitations` e na gestão da equipe). */
export const useInviteSharing = (): InviteSharing => {
  const { t } = useTranslation();
  const { activeCompany } = useCompany();
  const companyName = activeCompany?.name ?? "";

  const share = useCallback(
    async (invitation: InvitationInfo): Promise<void> => {
      const text = invitation.team
        ? t("convites:share.textTeam", { company: companyName, position: invitation.position.name, team: invitation.team.name })
        : t("convites:share.text", { company: companyName, position: invitation.position.name });
      const result = await shareLink({ title: t("convites:share.title"), text, url: invitation.url });
      if (result === "copied") notifySuccess(t("convites:copied"));
      if (result === "failed") notifyError(t("convites:copyFailed"));
    },
    [t, companyName],
  );

  const copy = useCallback(
    async (invitation: InvitationInfo): Promise<boolean> => {
      if (await copyText(invitation.url)) {
        notifySuccess(t("convites:copied"));
        return true;
      }
      notifyError(t("convites:copyFailed"));
      return false;
    },
    [t],
  );

  return { share, copy, shareSupported: canShare() };
};

export default useInviteSharing;
